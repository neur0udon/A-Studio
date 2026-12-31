using System;
using System.IO;
using System.Text.Json;

namespace AStudio;

// Up=-1 keeps the original automatic/native Up brush until the author
// explicitly chooses one of the three directions.
internal readonly record struct BrushState81(int Air,int Ground,int Crush,int Nodes,
    int Sky=1,int Up=-1,int Down=1,bool Plane=false,bool Damage=false);

internal sealed partial class DeskPrefs
{
    const string CurvesR7File = "curves-r7.json";
    const int CurvesR7MaxBytes = 256;
    // The standalone preferences tool doesn't link PenCurve. Codes 4–7
    // are Air-only combinations. RPE 4–29 uses shared codes 8–33.
    const int CurveMax813 = 33;
    static bool ValidGroundCurve813(int code) => code is >= 0 and <= 3 or >= 8 and <= CurveMax813;

    internal BrushState81 LoadCurvesR7()
    {
        lock (gate)
        {
            LabFiles.GuardFolder(root);
            var path = Path.Combine(root, CurvesR7File);
            LabFiles.GuardFile(path);
            return ReadCurvesR7Locked(path);
        }
    }

    internal void SaveCurvesR7(BrushState81 state)
    {
        var (air,ground,crush,nodes,sky,up,down,plane,damage)=state;
        if((uint)sky>=6||up is <-1 or >2||(uint)down>=3)
            throw new ArgumentOutOfRangeException(nameof(state));
        if (air is < 0 or > CurveMax813)
            throw new ArgumentOutOfRangeException(nameof(air));
        if (!ValidGroundCurve813(ground))
            throw new ArgumentOutOfRangeException(nameof(ground));
        if ((uint)crush > CurveMax813 || (uint)nodes >= 16)
            throw new ArgumentOutOfRangeException(nameof(crush));

        lock (gate)
        {
            if (ReadOnly)
                throw new IOException("设置为只读。");

            LabFiles.GuardFolder(root);
            var destination = Path.Combine(root, CurvesR7File);
            LabFiles.GuardFile(destination);

            if (ReadCurvesR7Locked(destination) == state)
                return;

            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { air, ground, crush, nodes, sky, up, down, plane, damage });
            var pending = Path.Combine(root, $"pending-curves-r7-{Guid.NewGuid():N}.json");
            LabFiles.GuardFile(pending);

            using (var f = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                LabFiles.CheckHandle(f);
                f.Write(bytes);
                f.Flush(true);
            }

            using (var stage = Preferences.DeskPin(pending, true))
            {
                if (stage.Length >= CurvesR7MaxBytes)
                    throw new InvalidDataException("Staged curves-r7.json exceeds 256 bytes.");
                var physical = Preferences.DeskRead(stage);
                if (!physical.AsSpan().SequenceEqual(bytes))
                    throw new IOException("Staged curves-r7.json verification failed.");
                if (DecodeCurvesR7(physical) != state)
                    throw new InvalidDataException("Staged curves-r7.json decode mismatch.");
                LabFiles.CheckHandle(stage);
                LabFiles.GuardFile(destination);
                File.Move(pending, destination, overwrite: true);
            }

            using var committed = Preferences.DeskPin(destination);
            if (committed.Length >= CurvesR7MaxBytes)
                throw new InvalidDataException("Committed curves-r7.json exceeds 256 bytes.");
            if (!Preferences.DeskRead(committed).AsSpan().SequenceEqual(bytes))
                throw new IOException("Committed curves-r7.json verification failed.");
        }
    }

    static BrushState81 ReadCurvesR7Locked(string path)
    {
        if (!File.Exists(path))
            return new(0, 0, 0, 3);

        using var stream = Preferences.DeskPin(path);
        if (stream.Length >= CurvesR7MaxBytes)
            throw new InvalidDataException("curves-r7.json exceeds 256 bytes.");
        return DecodeCurvesR7(Preferences.DeskRead(stream));
    }

    static BrushState81 DecodeCurvesR7(byte[] bytes)
    {
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties=false, MaxDepth=4 });
        var el = doc.RootElement;
        if (el.ValueKind != JsonValueKind.Object || el.EnumerateObject().Count() is not (2 or 4 or 9))
            throw new InvalidDataException("Invalid curves-r7.json root.");
        int air = ReadCurvesR7Value(el, "air", 0, CurveMax813);
        int ground = ReadCurvesR7Value(el, "ground", 0, CurveMax813);
        if (!ValidGroundCurve813(ground))
            throw new InvalidDataException("Invalid 'ground' value in curves-r7.json.");
        if (el.EnumerateObject().Count()==2) return new(air, ground, 0, 3);
        int crush=ReadCurvesR7Value(el,"crush",0,CurveMax813), nodes=ReadCurvesR7Value(el,"nodes",0,15);
        if (el.EnumerateObject().Count()==4) return new(air,ground,crush,nodes);
        bool Flag(string name){
            if(el.TryGetProperty(name,out var p)&&p.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return p.GetBoolean();
            throw new InvalidDataException($"Invalid '{name}' value in curves-r7.json.");
        }
        return new(air,ground,crush,nodes,ReadCurvesR7Value(el,"sky",0,5),
            ReadCurvesR7Value(el,"up",-1,2),ReadCurvesR7Value(el,"down",0,2),Flag("plane"),Flag("damage"));
    }

    static int ReadCurvesR7Value(JsonElement obj, string name, int min, int max)
    {
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.Number || !prop.TryGetInt32(out int value) || value < min || value > max)
            throw new InvalidDataException($"Invalid '{name}' value in curves-r7.json.");
        return value;
    }
}
