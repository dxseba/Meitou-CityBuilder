using Meitou.Modding;

namespace Meitou.CityBuilder;

/// <summary>
/// The saved state, in the mod's sidecar (the original keeps its own <c>saves/&lt;save&gt;.txt</c> beside its DLL, <c>KENSHI_CITY|8</c>): the roll
/// counter and every building by site id with its state, arrival, price, shop, template, last paid day, income and furnished flag. The people
/// are squads of the player's faction, saved by the game with their tags.
/// </summary>
internal sealed partial class CitySystem : IModSaveData
{
    const int Version = 4;

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(Version);
        w.Write(_rolls);
        w.Write(_places.Count);
        foreach (var p in _places.Values)
        {
            w.Write(p.Site);
            w.Write(p.Record);
            w.Write((int)p.State);
            w.Write(p.ArriveAt);
            w.Write(p.Price);
            w.Write(p.Shop);
            w.Write(p.Template);
            w.Write(p.LastPaidDay);
            w.Write(p.Income);
            w.Write(p.LastGuests);
            w.Write(p.Furnished);
            w.Write(p.Pieces.Count);
            foreach (string piece in p.Pieces) w.Write(piece);
            w.Write(p.PendingGuards);
            w.Write(p.GuestDay);
            w.Write(p.Restore);
            w.Write(p.Location.HasValue);
            if (p.Location is { } at)
            {
                w.Write(at.X);
                w.Write(at.Y);
                w.Write(at.Z);
            }
        }

        WriteTidy(w);
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        int version = r.ReadInt32();
        if (version is < 1 or > Version) throw new InvalidDataException("Unknown City save version");

        _ownState = true;
        _rolls = r.ReadUInt64();
        _places.Clear();
        for (int count = r.ReadInt32(), i = 0; i < count; i++)
        {
            var p = ReadPlace(r, version);
            _places[p.Site] = p;
        }

        if (version >= 2) ReadTidy(r);
    }

    static CityPlace ReadPlace(BinaryReader r, int version)
    {
        var p = new CityPlace { Site = r.ReadString(), Record = r.ReadString() };
        p.State = (PlaceState)r.ReadInt32();
        p.ArriveAt = r.ReadDouble();
        p.Price = r.ReadInt64();
        p.Shop = r.ReadInt32();
        p.Template = r.ReadString();
        p.LastPaidDay = r.ReadInt32();
        p.Income = r.ReadInt64();
        p.LastGuests = r.ReadInt32();
        p.Furnished = r.ReadBoolean();
        if (version >= 2) ReadV2(r, p);
        if (version >= 3) p.Restore = r.ReadBoolean();
        if (version >= 4 && r.ReadBoolean()) p.Location = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        return p;
    }

    // Meitou imports can omit mod state. Read only the original City records, never the old world's tidy jobs.
    Dictionary<string, CityPlace> ImportedSales(Meitou.Simulation.World world)
    {
        if (_ownState || world.Start.Kind != Meitou.Simulation.WorldStartKind.Import ||
            world.Start.SaveFolder is not { } folder) return [];
        try
        {
            string path = Path.Combine(folder, "meitou-mods", _modId + ".dat");
            if (!File.Exists(path)) return [];
            using var file = File.OpenRead(path);
            using var header = new BinaryReader(file);
            if (header.ReadUInt32() != 0x444D544D || header.ReadInt32() != 1) return [];
            int entries = header.ReadInt32();
            for (int i = 0; i < entries; i++)
            {
                string key = header.ReadString();
                int length = header.ReadInt32();
                if (length < 0 || length > file.Length - file.Position) return [];
                if (key != "city") { file.Position += length; continue; }

                if (length > 32 * 1024 * 1024) return [];
                using var r = new BinaryReader(new MemoryStream(header.ReadBytes(length)));
                int version = r.ReadInt32();
                if (version is < 1 or > Version) return [];
                r.ReadUInt64();
                var sales = new Dictionary<string, CityPlace>(StringComparer.Ordinal);
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var p = ReadPlace(r, version);
                    if (p.State == PlaceState.Open) sales[p.Site] = p;
                }
                return sales;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            Log?.Invoke($"City: could not read imported sales: {e.Message}");
        }
        return [];
    }

    static void ReadV2(BinaryReader r, CityPlace p)
    {
        for (int pieces = r.ReadInt32(), k = 0; k < pieces; k++) p.Pieces.Add(r.ReadString());
        p.PendingGuards = r.ReadInt32();
        p.GuestDay = r.ReadInt32();
    }
}
