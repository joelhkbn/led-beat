using System.Security;
using Microsoft.Win32;

namespace LedBeat.Ec;

public sealed class BoardIdentity
{
    public string BoardManufacturer { get; init; } = "";
    public string BoardProduct { get; init; } = "";
    public string SystemManufacturer { get; init; } = "";
    public string SystemProduct { get; init; } = "";
}

public interface IBoardIdentityProvider
{
    BoardIdentity ReadBoardIdentity();
}

public sealed class RegistryBoardIdentityProvider : IBoardIdentityProvider
{
    public BoardIdentity ReadBoardIdentity()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            if (key == null)
                throw new EcException("Identitas board tidak tersedia (registry BIOS tidak dapat dibaca).");

            string Read(string name) => (key.GetValue(name) as string) ?? "";
            return new BoardIdentity
            {
                BoardManufacturer = Read("BaseBoardManufacturer"),
                BoardProduct = Read("BaseBoardProduct"),
                SystemManufacturer = Read("SystemManufacturer"),
                SystemProduct = Read("SystemProductName")
            };
        }
        catch (EcException)
        {
            throw;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            throw new EcException("Identitas board tidak dapat diverifikasi: " + ex.Message);
        }
    }
}

/// <summary>
/// Fail-closed allowlist for the only officially supported board/EC combination.
/// </summary>
public static class HardwareAllowlist
{
    public const string SupportedBoardManufacturer = "IP3";
    public const string SupportedBoardProduct = "ARN39-140H-YD";
    public const byte SupportedChipId1 = 0x55;
    public const byte SupportedChipId2 = 0x70;

    public static string ValidateBoard(BoardIdentity board)
    {
        if (board == null) return "identitas board tidak tersedia";
        string manufacturer = Normalize(board.BoardManufacturer);
        string product = Normalize(board.BoardProduct);
        if (manufacturer.Length == 0) return "BaseBoardManufacturer kosong";
        if (product.Length == 0) return "BaseBoardProduct kosong";
        if (!string.Equals(manufacturer, SupportedBoardManufacturer, StringComparison.Ordinal))
            return $"board tidak didukung (manufacturer '{board.BoardManufacturer}')";
        if (!string.Equals(product, SupportedBoardProduct, StringComparison.Ordinal) &&
            !string.Equals(product, SupportedBoardManufacturer + " " + SupportedBoardProduct, StringComparison.Ordinal))
            return $"board tidak didukung (product '{board.BoardProduct}')";
        return null;
    }

    public static string ValidateChip(byte chipId1, byte chipId2)
    {
        if (chipId1 != SupportedChipId1 || chipId2 != SupportedChipId2)
            return $"EC tidak didukung (ID 0x{chipId1:X2} 0x{chipId2:X2})";
        return null;
    }

    public static string Validate(BoardIdentity board, byte chipId1, byte chipId2)
    {
        return ValidateBoard(board) ?? ValidateChip(chipId1, chipId2);
    }

    public static void EnsureAllowed(BoardIdentity board, byte chipId1, byte chipId2)
    {
        string reason = Validate(board, chipId1, chipId2);
        if (reason != null) throw new EcException("Hardware tidak didukung: " + reason + ".");
    }

    public static void EnsureBoardAllowed(BoardIdentity board)
    {
        string reason = ValidateBoard(board);
        if (reason != null) throw new EcException("Hardware tidak didukung: " + reason + ".");
    }

    private static string Normalize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return string.Join(" ", value.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }
}
