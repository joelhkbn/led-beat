using System.Text.Json;

namespace LedBeat.Ec;

public sealed class EcBaseline
{
    public string BoardProduct { get; set; } = "";
    public byte ChipId1 { get; set; }
    public byte ChipId2 { get; set; }
    public byte Gpcra1 { get; set; }
    public byte Dcr1 { get; set; }
    public byte Kblt { get; set; }
}

public interface IEcBaselineStore
{
    EcBaseline TryLoad();
    void Save(EcBaseline baseline);
    void Clear();
}

public sealed class MemoryEcBaselineStore : IEcBaselineStore
{
    private readonly object _sync = new();
    private EcBaseline _value;

    public EcBaseline TryLoad()
    {
        lock (_sync)
        {
            return _value == null ? null : Clone(_value);
        }
    }

    public void Save(EcBaseline baseline)
    {
        if (baseline == null) throw new ArgumentNullException(nameof(baseline));
        lock (_sync) _value = Clone(baseline);
    }

    public void Clear()
    {
        lock (_sync) _value = null;
    }

    private static EcBaseline Clone(EcBaseline b) => new()
    {
        BoardProduct = b.BoardProduct,
        ChipId1 = b.ChipId1,
        ChipId2 = b.ChipId2,
        Gpcra1 = b.Gpcra1,
        Dcr1 = b.Dcr1,
        Kblt = b.Kblt
    };
}

public sealed class FileEcBaselineStore : IEcBaselineStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private readonly string _path;

    public FileEcBaselineStore(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path baseline tidak valid.", nameof(path));
        _path = Path.GetFullPath(path);
    }

    public EcBaseline TryLoad()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            string json = File.ReadAllText(_path);
            var baseline = JsonSerializer.Deserialize<EcBaseline>(json, JsonOptions);
            if (baseline == null || string.IsNullOrWhiteSpace(baseline.BoardProduct))
                throw new EcException("Baseline EC tersimpan rusak atau tidak lengkap.");
            return baseline;
        }
        catch (EcException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EcException("Baseline EC tersimpan tidak dapat dibaca: " + ex.Message);
        }
    }

    public void Save(EcBaseline baseline)
    {
        if (baseline == null) throw new ArgumentNullException(nameof(baseline));
        string dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = _path + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            string json = JsonSerializer.Serialize(baseline, JsonOptions);
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(fs))
            {
                writer.Write(json);
                writer.Flush();
                fs.Flush(true);
            }
            File.Move(temp, _path, true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_path)) File.Delete(_path);
        }
        catch (Exception ex)
        {
            throw new EcException("Baseline EC tidak dapat dihapus: " + ex.Message);
        }
    }
}
