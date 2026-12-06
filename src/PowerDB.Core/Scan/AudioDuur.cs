namespace PowerDB.Core;

public static class AudioDuur
{
    public static int Milliseconden(string pad, long grootte, int? bitrateKbps)
    {
        if (pad.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (File.Exists(pad))
                {
                    var wav = Wav(pad);
                    if (wav > 0)
                        return wav;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        if (grootte <= 0 || bitrateKbps is not > 0)
            return 0;
        var ms = grootte * 8L / bitrateKbps.Value;
        return ms > int.MaxValue ? int.MaxValue : (int)ms;
    }

    static int Wav(string pad)
    {
        using var stroom = File.OpenRead(pad);
        using var lezer = new BinaryReader(stroom);
        if (stroom.Length < 44)
            return 0;
        if (new string(lezer.ReadChars(4)) != "RIFF")
            return 0;
        lezer.ReadInt32();
        if (new string(lezer.ReadChars(4)) != "WAVE")
            return 0;

        var byteRate = 0;
        var data = 0;
        while (stroom.Position + 8 <= stroom.Length)
        {
            var id = new string(lezer.ReadChars(4));
            var size = lezer.ReadInt32();
            if (size < 0 || stroom.Position + size > stroom.Length)
                return 0;
            if (id == "fmt " && size >= 16)
            {
                lezer.ReadInt16();
                lezer.ReadInt16();
                lezer.ReadInt32();
                byteRate = lezer.ReadInt32();
                var rest = size - 12;
                if (rest > 0)
                    lezer.ReadBytes(rest);
            }
            else if (id == "data")
            {
                data = size;
                break;
            }
            else
            {
                lezer.ReadBytes(size);
            }

            if ((size & 1) == 1 && stroom.Position < stroom.Length)
                lezer.ReadByte();
        }

        if (byteRate <= 0 || data <= 0)
            return 0;
        var ms = data * 1000L / byteRate;
        return ms > int.MaxValue ? int.MaxValue : (int)ms;
    }
}
