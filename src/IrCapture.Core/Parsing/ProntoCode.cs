using System.Globalization;

namespace IrCapture.Core.Parsing;

/// <summary>
/// A Pronto Hex code: a raw copy of an IR signal's timing, which ESPHome prints for remotes it has no decoder for.
/// Layout: <c>0000 FFFF A B</c> then A + B pairs of (on, off) times. <c>0000</c> marks a modulated code, <c>FFFF</c>
/// encodes the carrier frequency, A is the number of pairs sent once and B the number of pairs that repeat.
/// Times are counted in carrier cycles.
/// </summary>
public sealed class ProntoCode
{
    public const int HeaderWords = 4;

    // The trailing gap of a captured code is the receiver's idle time, not something the remote decides, so it
    // is replaced by a fixed value (about 27 ms at 38 kHz). Only done for codes with no repeat section.
    private const ushort TrailingGap = 0x0400;

    // Timings within this ratio of their neighbour belong to one cluster (one nominal duration).
    private const double Tolerance = 1.2;

    private readonly ushort[] _words;

    private ProntoCode(ushort[] words)
    {
        _words = words;
    }

    public IReadOnlyList<ushort> Words => _words;

    /// <summary>The frequency word (second word of the code).</summary>
    public int FrequencyWord => _words[1];

    public double FrequencyHz => 1_000_000.0 / (FrequencyWord * 0.241246);

    /// <summary>Pairs that are sent once.</summary>
    public int OncePairs => _words[2];

    /// <summary>Pairs that are sent again while the button is held.</summary>
    public int RepeatPairs => _words[3];

    /// <summary>Short description, such as "38 kHz, 26 pulse pairs".</summary>
    public string Summary
    {
        get
        {
            var khz = Math.Round(FrequencyHz / 1000.0, 1).ToString("0.#", CultureInfo.InvariantCulture);
            var text = $"{khz} kHz, {OncePairs} pulse pairs";
            return RepeatPairs > 0 ? text + $", {RepeatPairs} repeating" : text;
        }
    }

    /// <summary>True only for a well-formed modulated code whose word count matches its header.</summary>
    public static bool TryParse(string? text, out ProntoCode? code)
    {
        code = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < HeaderWords)
        {
            return false;
        }

        var words = new ushort[tokens.Length];
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Length > 4 || !ushort.TryParse(tokens[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out words[i]))
            {
                return false;
            }
        }

        var pairs = words[2] + words[3];
        if (words[0] != 0 || words[1] == 0 || pairs == 0 || tokens.Length != HeaderWords + 2 * pairs)
        {
            return false;
        }

        code = new ProntoCode(words);
        return true;
    }

    /// <summary>Four-digit upper-case hex words separated by single spaces, as ESPHome prints and accepts them.</summary>
    public override string ToString() => string.Join(" ", _words.Select(w => w.ToString("X4", CultureInfo.InvariantCulture)));

    /// <summary>
    /// Snaps every timing to the middle value of its cluster, so the small differences between two presses of the
    /// same button disappear, and fixes the trailing gap. Running it again changes nothing.
    /// </summary>
    public ProntoCode Normalize()
    {
        var words = (ushort[])_words.Clone();
        var timing = TimingIndexes();
        var clusters = ClusterValues(timing.Select(i => (int)words[i]));

        foreach (var i in timing)
        {
            words[i] = (ushort)clusters[words[i]].Representative;
        }

        if (RepeatPairs == 0)
        {
            words[^1] = TrailingGap;
        }

        return new ProntoCode(words);
    }

    /// <summary>
    /// The code's shape: the carrier, the pair counts and which cluster each timing belongs to (0 is the shortest).
    /// Two presses of the same button have the same shape even though their numbers differ a little.
    /// </summary>
    public string Signature()
    {
        var timing = TimingIndexes();
        var clusters = ClusterValues(timing.Select(i => (int)_words[i]));
        var shape = string.Join(",", timing.Select(i => clusters[_words[i]].Index.ToString(CultureInfo.InvariantCulture)));
        return $"{FrequencyWord:X4}|{OncePairs}|{RepeatPairs}|{shape}";
    }

    /// <summary>Normalizes <paramref name="text"/> when it is a valid code; false (and the text unchanged) otherwise.</summary>
    public static bool TryNormalize(string? text, out string normalized)
    {
        if (TryParse(text, out var code) && code is not null)
        {
            normalized = code.Normalize().ToString();
            return true;
        }

        normalized = text ?? string.Empty;
        return false;
    }

    /// <summary>Positions of the timing words that describe the signal (everything after the header, bar the fixed trailing gap).</summary>
    private List<int> TimingIndexes()
    {
        var indexes = new List<int>();
        var last = _words.Length - 1;
        for (var i = HeaderWords; i < _words.Length; i++)
        {
            if (i == last && RepeatPairs == 0)
            {
                continue;
            }

            indexes.Add(i);
        }

        return indexes;
    }

    private sealed record Cluster(int Index, int Representative);

    /// <summary>
    /// Groups timings that sit close together. Neighbouring distinct values join one cluster while each is within
    /// 20% (plus one cycle) of the one before it. A cluster is represented by its median, and because the split
    /// rule only looks at neighbours, the representatives of different clusters always stay apart, so normalizing
    /// twice gives the same result.
    /// </summary>
    private static Dictionary<int, Cluster> ClusterValues(IEnumerable<int> values)
    {
        var map = new Dictionary<int, Cluster>();
        var counts = values.GroupBy(v => v).OrderBy(g => g.Key).Select(g => (Value: g.Key, Count: g.Count())).ToList();

        var group = new List<(int Value, int Count)>();
        var index = 0;

        void Flush()
        {
            if (group.Count == 0)
            {
                return;
            }

            var total = group.Sum(g => g.Count);
            var middle = (total - 1) / 2;   // zero-based position of the median in the expanded, sorted list
            var seen = 0;
            var representative = group[0].Value;
            foreach (var (value, count) in group)
            {
                seen += count;
                if (seen > middle)
                {
                    representative = value;
                    break;
                }
            }

            foreach (var (value, _) in group)
            {
                map[value] = new Cluster(index, Math.Max(1, representative));
            }

            index++;
            group.Clear();
        }

        foreach (var entry in counts)
        {
            if (group.Count > 0 && entry.Value > group[^1].Value * Tolerance + 1)
            {
                Flush();
            }

            group.Add(entry);
        }

        Flush();
        return map;
    }
}
