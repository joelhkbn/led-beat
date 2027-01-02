using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace LedBeat.Ec;

/// <summary>
/// Grants the configured operator account PROCESS_QUERY_LIMITED_INFORMATION on the
/// EC service process only, so the client can verify the live service process identity
/// without elevation. Existing process DACL entries are preserved and no broader access
/// (no write/terminate/dup-handle, no groups) is granted.
/// </summary>
public static class ServiceProcessSecurity
{
    internal const int ProcessQueryLimitedInformation = 0x1000;
    private const int SeKernelObject = 6;
    private const uint DaclSecurityInformation = 0x00000004;

    [DllImport("advapi32.dll", SetLastError = false)]
    private static extern uint GetSecurityInfo(IntPtr handle, int objectType, uint securityInfo,
        out IntPtr sidOwner, out IntPtr sidGroup, out IntPtr dacl, out IntPtr sacl, out IntPtr securityDescriptor);

    [DllImport("advapi32.dll", SetLastError = false)]
    private static extern uint SetSecurityInfo(IntPtr handle, int objectType, uint securityInfo,
        IntPtr sidOwner, IntPtr sidGroup, IntPtr dacl, IntPtr sacl);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern uint GetSecurityDescriptorLength(IntPtr securityDescriptor);

    public static void GrantOperatorQuery(SecurityIdentifier operatorSid)
    {
        OperatorIdentityStore.ValidateOperatorSid(operatorSid);
        GrantQueryLimitedInformation(GetCurrentProcess(), operatorSid);
    }

    internal static void GrantQueryLimitedInformation(IntPtr processHandle, SecurityIdentifier operatorSid)
    {
        if (processHandle == IntPtr.Zero)
            throw new EcException("Handle proses layanan EC tidak valid.");
        OperatorIdentityStore.ValidateOperatorSid(operatorSid);

        RawSecurityDescriptor descriptor = ReadDescriptor(processHandle);
        RawAcl acl = descriptor.DiscretionaryAcl;
        if (acl == null)
            throw new EcException("ACL proses layanan EC tidak tersedia.");

        foreach (GenericAce ace in acl)
        {
            if (ace is CommonAce common &&
                common.AceQualifier == AceQualifier.AccessAllowed &&
                common.SecurityIdentifier.Equals(operatorSid) &&
                (common.AccessMask & ProcessQueryLimitedInformation) == ProcessQueryLimitedInformation)
            {
                return;
            }
        }

        acl.InsertAce(acl.Count, new CommonAce(
            AceFlags.None,
            AceQualifier.AccessAllowed,
            ProcessQueryLimitedInformation,
            operatorSid,
            false,
            null));

        byte[] aclBytes = new byte[acl.BinaryLength];
        acl.GetBinaryForm(aclBytes, 0);
        IntPtr newAcl = Marshal.AllocHGlobal(aclBytes.Length);
        try
        {
            Marshal.Copy(aclBytes, 0, newAcl, aclBytes.Length);
            uint err = SetSecurityInfo(processHandle, SeKernelObject, DaclSecurityInformation,
                IntPtr.Zero, IntPtr.Zero, newAcl, IntPtr.Zero);
            if (err != 0)
                throw new EcException($"Gagal memperbarui ACL proses layanan EC (kode {err}): {new Win32Exception((int)err).Message}");
        }
        finally
        {
            Marshal.FreeHGlobal(newAcl);
        }
    }

    internal static List<(SecurityIdentifier Sid, int AccessMask)> ReadAllowAcesForTests(IntPtr processHandle)
    {
        RawSecurityDescriptor descriptor = ReadDescriptor(processHandle);
        var result = new List<(SecurityIdentifier, int)>();
        RawAcl acl = descriptor.DiscretionaryAcl;
        if (acl == null) return result;
        foreach (GenericAce ace in acl)
        {
            if (ace is CommonAce common && common.AceQualifier == AceQualifier.AccessAllowed)
                result.Add((common.SecurityIdentifier, common.AccessMask));
        }
        return result;
    }

    private static RawSecurityDescriptor ReadDescriptor(IntPtr processHandle)
    {
        uint err = GetSecurityInfo(processHandle, SeKernelObject, DaclSecurityInformation,
            out _, out _, out IntPtr dacl, out _, out IntPtr sd);
        if (err != 0)
            throw new EcException($"Gagal membaca ACL proses layanan EC (kode {err}): {new Win32Exception((int)err).Message}");
        try
        {
            if (sd == IntPtr.Zero || dacl == IntPtr.Zero)
                throw new EcException("ACL proses layanan EC tidak tersedia.");
            uint len = GetSecurityDescriptorLength(sd);
            if (len == 0 || len > 1024 * 1024)
                throw new EcException("Ukuran security descriptor proses layanan EC tidak valid.");
            byte[] bytes = new byte[len];
            Marshal.Copy(sd, bytes, 0, (int)len);
            return new RawSecurityDescriptor(bytes, 0);
        }
        finally
        {
            if (sd != IntPtr.Zero) LocalFree(sd);
        }
    }
}
