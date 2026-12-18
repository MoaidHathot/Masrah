using System.Numerics;

namespace Masrah.Examples;

/// <summary>One optical bench. Positions are zero-based, in row-major order.</summary>
public sealed class RelayBoard
{
    public const int Columns = 9, Rows = 6;
    private const int Cells = Columns * Rows;
    private const string Colors = "_rgybmcw"; // additive RGB bit masks, 1 through 7

    // Each diagram is a working circuit. Scramble bits correspond to the rotors
    // in reading order. S and Z pass straight AND reflect like / and \ respectively.
    private sealed record Layout(string Title, string Lesson, int Scramble, params string[] Map);
    private static readonly Layout[] Rooms =
    [
        new("First light", "Turn G5 to send red to the dark R ring.", 0b1000,
            "....#....",
            @"../...\..",
            "....#....",
            "B.......b",
            @"R./.#.\.r",
            "....#...."),
        new("Switchback", "Beams cross without mixing in open air.", 0b101010,
            ".#.......",
            @"G..\../.r",
            "./..../..",
            "..#..#.#.",
            @"R/.\....g",
            "...#..#.."),
        new("Three ways", "Double mirrors split: one ray goes straight, one turns.", 0b1011,
            "../.....b",
            "....##...",
            "B.S...Z.b",
            ".#..#....",
            "....#....",
            @"......\.b"),
        new("Ultraviolet", "Feed red and blue to +. Magenta exits right.", 0b111,
            ".....#...",
            "R..Z....r",
            @"...\..+.m",
            ".#.#.....",
            "B.....S.b",
            "..#...#.."),
        new("Feedback", "Loops are safe. Light all four blue taps and the green one.", 0b1111,
            "....#.b..",
            "b.S...Z..",
            "...#...#.",
            "G.......g",
            "B.Z...S.b",
            "..b.#...."),
        new("Double exposure", "Split green twice. R + G = Y and G + B = C.", 0b011011,
            @"R.....\..",
            "../...+.y",
            "G.S.Z...g",
            ".#....#..",
            @"..#.\..+c",
            "B....../."),
        new("White hot", "Split yellow after the first +. Mix it with blue for white.", 0b111011,
            "R...Z...r",
            "../.....g",
            "G.S.+.Z.y",
            ".#.#....#",
            @"..#...\+w",
            "B......Sb"),
        new("Supernova", "Two mixers need blue. Add red to cyan at the final + for white.", 0b11101101,
            "G..Z....g",
            @".#.\..+Zc",
            "B.Z...S.b",
            "....#..+w",
            @".#\..+..m",
            "R....S.Sr")
    ];

    public static int LevelCount => Rooms.Length;
    public int Level { get; }
    public string Title => layout.Title;
    public string Lesson => layout.Lesson;
    public int Moves => history.Count;
    public int Par { get; }
    public int Powered { get; private set; }
    public int GoalCount => targets.Length;
    public bool Solved => GoalCount > 0 && Powered == GoalCount;
    public bool Solvable => solutions.Count > 0;
    public int SolutionCount => solutions.Count;
    internal int Orientation => orientation;
    public ReadOnlySpan<int> Rotors => rotors;
    public ReadOnlySpan<int> Targets => targets;

    private readonly Layout layout;
    private readonly string map;
    private readonly int[] rotors, targets, sources;
    private readonly int[] bit = new int[Cells];
    private readonly List<int> solutions = [];
    private readonly Stack<int> history = new();
    private int orientation;

    // Exactly four outgoing directions per cell. Each RGB bit can be added to
    // a directed edge only once, even with feedback through several splitters.
    private readonly byte[] output = new byte[Cells * 4];
    private readonly int[] distance = new int[Cells * 4];
    private readonly byte[] received = new byte[Cells];
    private readonly int[] queue = new int[Cells * 4 * 3];
    private int tail;

    public RelayBoard(int level) : this(level, level >= 1 && level <= LevelCount ? Rooms[level - 1]
        : throw new ArgumentOutOfRangeException(nameof(level))) { }

    public const string Tools = @"./\SZ#+RGBrgybmcw";
    public string Share() => "PR1:" + string.Create(Cells, this, static (span, board) =>
    {
        for (var i = 0; i < span.Length; i++) span[i] = board.Tile(i);
    });

    // Incomplete diagrams are valid during editing. Never enumerate an unbounded search space.
    public static RelayBoard Import(string text)
    {
        var raw = text.Trim();
        if (!raw.StartsWith("PR1:", StringComparison.Ordinal) || raw.Length != Cells + 4 || raw.AsSpan(4).ContainsAnyExcept(Tools.AsSpan()))
            throw new FormatException("Expected PR1: and 54 optical tiles.");
        if (raw.Skip(4).Count(c => c is '/' or '\\' or 'S' or 'Z') > 12) throw new FormatException("At most 12 rotors per circuit.");
        return new(0, new("Workshop", "Power all the rings.", 0, Enumerable.Range(0, Rows).Select(i => raw.Substring(4 + i * Columns, Columns)).ToArray()));
    }

    private RelayBoard(int level, Layout diagram)
    {
        Level = level;
        layout = diagram;
        if (layout.Map.Length != Rows || layout.Map.Any(row => row.Length != Columns))
            throw new InvalidOperationException($"Invalid grid in {Title}.");
        map = string.Concat(layout.Map);
        var cells = Enumerable.Range(0, Cells);
        rotors = cells.Where(i => map[i] is '/' or '\\' or 'S' or 'Z').ToArray();
        targets = cells.Where(i => char.IsAsciiLetterLower(map[i])).ToArray();
        sources = cells.Where(i => map[i] is 'R' or 'G' or 'B').ToArray();
        if (rotors.Length > 12 || level != 0 && (rotors.Length == 0 || targets.Length == 0) || layout.Scramble >= 1 << rotors.Length)
            throw new InvalidOperationException($"Invalid optics in {Title}.");
        for (var i = 0; i < rotors.Length; i++) bit[rotors[i]] = 1 << i;

        // Enumerate this small room once, not per frame. This also finds alternate
        // solutions, so hints never require undoing an equally good route.
        for (var mask = 0; mask < 1 << rotors.Length; mask++)
        {
            Trace(mask);
            if (Solved) solutions.Add(mask);
        }
        Reset();
        if (level != 0 && (!Solvable || Solved)) throw new InvalidOperationException($"Invalid puzzle in {Title}.");
        Par = Solvable ? BitOperations.PopCount((uint)NearestChanges()) : -1;
    }

    public char Tile(int index) => (orientation & bit[index]) == 0 ? map[index] : map[index] switch
    {
        '/' => '\\',
        '\\' => '/',
        'S' => 'Z',
        _ => 'S'
    };
    public int Target(int index) => Colors.IndexOf(map[index]);
    public int Received(int index) => received[index];
    internal int Beam(int index, int direction) => output[index * 4 + direction];
    internal int Distance(int index, int direction) => distance[index * 4 + direction];
    internal int Arm(int index, int direction)
    {
        var neighbor = Neighbor(index, direction);
        return Beam(index, direction) | (neighbor < 0 ? 0 : Beam(neighbor, direction ^ 2));
    }
    internal static char Letter(int light) => light > 0 ? char.ToUpperInvariant(Colors[light]) : '-';

    public bool Turn(int index)
    {
        if ((uint)index >= Cells || bit[index] == 0 || Solved) return false;
        history.Push(index);
        Trace(orientation ^ bit[index]);
        return true;
    }

    public int Undo()
    {
        if (!history.TryPop(out var index)) return -1;
        Trace(orientation ^ bit[index]);
        return index;
    }

    public void Reset()
    {
        history.Clear();
        Trace(layout.Scramble);
    }

    /// <summary>One turn on a shortest route from the current board, or -1 if solved.</summary>
    public int Hint() => Solved || !Solvable ? -1 : rotors[BitOperations.TrailingZeroCount((uint)NearestChanges())];

    private int NearestChanges()
    {
        var best = -1;
        foreach (var solution in solutions)
        {
            var changes = orientation ^ solution;
            if (BitOperations.PopCount((uint)changes) < BitOperations.PopCount((uint)best)) best = changes;
        }
        return best;
    }

    // Directions clockwise: east, south, west, north. Light passes through
    // crossings independently; only a mixer (+) sends all inputs onto one edge.
    internal static int Neighbor(int index, int direction) => direction switch
    {
        0 => index % Columns == Columns - 1 ? -1 : index + 1,
        1 => index + Columns >= Cells ? -1 : index + Columns,
        2 => index % Columns == 0 ? -1 : index - 1,
        _ => index < Columns ? -1 : index - Columns
    };

    private void Send(int index, int direction, int light, int hops = 0)
    {
        var edge = index * 4 + direction;
        var added = light & ~output[edge];
        if (added == 0) return;
        if (output[edge] == 0) distance[edge] = hops;
        output[edge] |= (byte)added;
        // Packed work item: cell | direction (2 bits) | new RGB channels (3 bits).
        queue[tail++] = (edge << 3) | added;
    }

    private void Trace(int mask)
    {
        orientation = mask;
        Array.Clear(output);
        Array.Clear(received);
        tail = 0;
        foreach (var i in sources) Send(i, 0, Colors.IndexOf(char.ToLowerInvariant(map[i])));
        for (var head = 0; head < tail; head++)
        {
            var entry = queue[head];
            var direction = (entry >> 3) & 3;
            var light = entry & 7;
            var hops = distance[entry >> 3] + 1;
            var next = Neighbor(entry >> 5, direction);
            if (next < 0) continue;
            received[next] |= (byte)light;
            var tile = Tile(next);
            switch (tile)
            {
                case '.': Send(next, direction, light, hops); break;
                case '+': Send(next, 0, light, hops); break;
                case '/' or '\\' or 'S' or 'Z':
                    if (tile is 'S' or 'Z') Send(next, direction, light, hops);
                    Send(next, direction ^ (tile is '/' or 'S' ? 3 : 1), light, hops);
                    break;
                    // Receivers, emitters and baffles absorb the ray.
            }
        }
        Powered = 0;
        foreach (var index in targets) if (received[index] == Target(index)) Powered++;
    }
}
