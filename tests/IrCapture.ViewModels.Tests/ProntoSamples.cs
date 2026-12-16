namespace IrCapture.ViewModels.Tests;

/// <summary>Pronto codes shaped like the Symphonic WV806 DVD/VCR remote's capture: 38 kHz, a 3.5 ms leader, 24 bits and a stop pulse.</summary>
internal static class ProntoSamples
{
    // The first 13 and last 4 bits are read from the captured dump; the middle 7 are filled in.
    public const string BitsA = "0001010000011" + "0110100" + "1110";
    public const string BitsB = "0001010000011" + "0110100" + "1011";

    /// <summary>A code like ESPHome dumps it. <paramref name="seed"/> adds a cycle or so of jitter, as repeated presses have.</summary>
    public static string Make(string bits, int seed)
    {
        var rng = new Random(seed);
        int J(int v) => v + rng.Next(-1, 2);

        var words = new List<int> { 0x0000, 0x006D, bits.Length + 2, 0x0000, J(0x85), J(0x86) };
        foreach (var bit in bits)
        {
            words.Add(J(0x21));
            words.Add(bit == '1' ? J(0x65) : J(0x22));
        }

        words.Add(J(0x20));    // stop pulse
        words.Add(J(0x181));   // the receiver's idle time
        return string.Join(" ", words.Select(w => w.ToString("X4")));
    }

    /// <summary>The log lines ESPHome prints for one code: Beo4's debug line, the header, then 230-character chunks, each with colour codes.</summary>
    public static string[] DumpLines(string code)
    {
        var lines = new List<string>
        {
            "\u001b[0;36m[D][remote.beo4:085]: Beo4: n_sym=52\u001b[0m",
            "\u001b[0;32m[I][remote.pronto:231]: Received Pronto: data=\u001b[0m",
        };

        var rest = code;
        while (true)
        {
            var chunk = rest.Length <= 230 ? rest : rest[..230];
            lines.Add($"\u001b[0;32m[I][remote.pronto:239]: {chunk}\u001b[0m");
            if (rest.Length <= 230)
            {
                break;
            }

            rest = rest[230..];
        }

        return lines.ToArray();
    }
}
