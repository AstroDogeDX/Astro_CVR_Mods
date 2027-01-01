namespace Astro.SwiftKeys;

internal sealed class Predictor
{

    private readonly PruningRadixTrie.PruningRadixTrie trie = new();
    private readonly Dictionary<(char, char), List<(string word, double bias, double length, float[] samples)>> paths = new();
    private readonly Dictionary<char, char[]> neighbors = new();
    private readonly Dictionary<string,string> contractions = new();
    private readonly Dictionary<string,long> frequency = new();
    // Only explicit, unambiguous mistakes qualify for automatic replacement.
    private static readonly Dictionary<string,string> commonErrors = new()
    {
        ["teh"]="the", ["hte"]="the", ["adn"]="and",
        ["taht"]="that", ["thta"]="that", ["thsi"]="this", ["tihs"]="this",
        ["wiht"]="with", ["wtih"]="with", ["waht"]="what",
        ["whre"]="where", ["woudl"]="would", ["coudl"]="could", ["shoudl"]="should",
        ["hwo"]="how", ["yuo"]="you", ["oyu"]="you", ["yoru"]="your",
        ["thier"]="their", ["recieve"]="receive", ["becuase"]="because",
        ["beacuse"]="because", ["definately"]="definitely", ["seperate"]="separate",
        ["tommorow"]="tomorrow", ["tomorow"]="tomorrow", ["freind"]="friend",
        ["wierd"]="weird", ["agian"]="again", ["wrold"]="world", ["helllo"]="hello"
    };

    internal Predictor()
    {
        const string alphabet = "abcdefghijklmnopqrstuvwxyz";
        foreach (char c in alphabet)
            neighbors[c] = alphabet.Where(other => Distance(c,other) <= 1.4).ToArray();

        using var reader = new StreamReader(typeof(Predictor).Assembly.GetManifestResourceStream("words"));
        // The subtitle dictionary counts contraction suffixes separately.
        // Use explicit spellings and weights for common conversational forms.
        AddContractions("don't you're can't", 900000);
        AddContractions("you've I've I'm I'll didn't it's that's we're he's she's what's", 400000);
        AddContractions("you'll you'd I'd we've we'll we'd they're they've they'll they'd he'll he'd she'll she'd " +
            "let's isn't aren't wasn't weren't doesn't won't wouldn't couldn't shouldn't haven't hasn't hadn't " +
            "there's here's who's where's how's why's when's", 120000);
        AddContractions("ain't mustn't needn't mightn't shan't could've should've would've might've must've " +
            "it'll it'd that'll that'd there'll there'd what'll what'd who'll who'd how'd y'all o'clock", 20000);
        var ambiguous = new HashSet<string>("its well were wed hell shell shed ill id lets cant wont".Split(' '));
        foreach (var term in "chilloutvr cvr vr avatar avatars headset trackers lobby world join desktop microphone".Split(' '))
            Add(term, 80000);
        while (reader.ReadLine() is string line)
        {
            int split = line.IndexOf(' ');
            if (split < 2 || split > 22 || !long.TryParse(line.Substring(split + 1), out long count)) continue;
            string word = line.Substring(0, split);
            if (contractions.ContainsKey(word) && !ambiguous.Contains(word)) continue;
            if (word.All(c => c >= 'a' && c <= 'z')) Add(word, count);
        }
    }

    private void AddContractions(string words, long count)
    {
        foreach (string word in words.Split(' '))
        {
            string letters = word.Replace("'","").ToLowerInvariant();
            contractions.Add(letters,word);
            Add(word,count,letters);
        }
    }

    private void Add(string word, long count, string letters = null)
    {
        if (letters == null) frequency[word] = count;
        trie.AddTerm(word.ToLowerInvariant(), count);
        letters ??= word;
        var key = (letters[0], letters[^1]);
        if (!paths.TryGetValue(key, out var group)) paths[key] = group = new();
        // Build gesture templates on the existing background loading task.
        var samples = new float[32];
        double length = Sample(letters,samples);
        // Discount rare subtitle fragments without dropping close gesture matches.
        double bias = Math.Log(count) * .075 - .12 * Math.Max(0, Math.Log(2000d/count));
        group.Add((word, bias, length, samples));
    }

    internal string Correction(string typed, bool hasCompletion, out bool automatic)
    {
        automatic = false;
        if (typed.Length < 3 || typed.Length > 18 || !typed.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')) return null;
        string word = typed.ToLowerInvariant();
        bool capitals = typed.All(char.IsUpper);
        if (!capitals && typed.Skip(1).Any(char.IsUpper)) return null;
        if (commonErrors.TryGetValue(word,out var best)) automatic = true;
        else
        {
            if (word.Length < 4 || frequency.ContainsKey(word) || contractions.ContainsKey(word)) return null;
            long score = 2000;
            void Consider(string candidate, int weight)
            {
                if (frequency.TryGetValue(candidate,out long count) && count*weight > score)
                {
                    score = count*weight;
                    best = candidate;
                }
            }
            var chars = word.ToCharArray();
            for (int i = 1; i < chars.Length; i++)
            {
                (chars[i-1],chars[i]) = (chars[i],chars[i-1]);
                Consider(new string(chars),4);
                (chars[i-1],chars[i]) = (chars[i],chars[i-1]);
            }
            // Avoid guessing missing letters or nearby key taps on unfinished words.
            if (!hasCompletion && best == null)
            {
                for (int i = 0; i <= chars.Length; i++)
                {
                    if (i < chars.Length)
                    {
                        Consider(word.Remove(i,1),1);
                        foreach (char neighbor in neighbors[word[i]])
                        {
                            chars[i] = neighbor;
                            Consider(new string(chars),1);
                        }
                        chars[i] = word[i];
                    }
                    for (char c = 'a'; c <= 'z'; c++) Consider(word.Insert(i,c.ToString()),1);
                }
            }
        }
        if (best == null) return null;
        if (capitals) return best.ToUpperInvariant();
        return char.IsUpper(typed[0]) ? char.ToUpperInvariant(best[0])+best.Substring(1) : best;
    }

    internal static int WordStart(string text, int end)
    {
        while (end > 0 && (char.IsLetter(text[end-1]) ||
            (end > 1 && text[end-1] is '\'' or '\u2019' && char.IsLetter(text[end-2])))) end--;
        return end;
    }

    internal string[] Suggest(string before)
    {
        string prefix = before.Substring(WordStart(before,before.Length));
        if (prefix.Length == 0)
        {
            var last = before.TrimEnd();
            int i = last.Length;
            while (i > 0 && char.IsLetter(last[i - 1])) i--;
            return (last.Substring(i).ToLowerInvariant() switch
            {
                "i" => "am have think", "you" => "are can want", "how" => "are do is",
                "are" => "you we they", "can" => "you I we", "see" => "you it the",
                "thank" => "you you! you.", "in" => "the a here", "want" => "to a it",
                "to" => "the join be", "what" => "is are do", "do" => "you we it",
                "the" => "world avatar game", "let" => "me us them", "join" => "me us you",
                _ => "I you the"
            }).Split(' ');
        }
        if (prefix.Length > 22) return Array.Empty<string>();
        string lookup = prefix.ToLowerInvariant().Replace('\u2019','\'');
        var matches = trie.GetTopkTermsForPrefix(lookup, 4, out _)
            .Where(p => p.term.Length > prefix.Length).Take(3)
            .Select(p => prefix + p.term.Substring(prefix.Length));
        // Also offer a correction when the typed prefix has passed the apostrophe.
        var corrections = contractions.Where(pair => pair.Key.StartsWith(lookup,StringComparison.Ordinal) &&
            pair.Value.IndexOf('\'') < lookup.Length)
            .Select(pair => prefix.Insert(pair.Value.IndexOf('\''),"'") + pair.Value.Substring(prefix.Length+1));
        return corrections.Concat(matches).Take(3)
            .Select(word => word.StartsWith("i'",StringComparison.Ordinal) ? "I" + word.Substring(1) : word)
            .ToArray();
    }

    // Key centers in units of one key. Compare paths at equal fractions of
    // distance travelled so pausing over a key doesn't distort the result.
    private static double Distance(char a, char b)
    {
        var p = Layout.Center(a);
        var q = Layout.Center(b);
        return Math.Sqrt((p.x-q.x)*(p.x-q.x) + (p.y-q.y)*(p.y-q.y));
    }

    private static double Sample(string keys, Span<float> points)
    {
        double length = 0;
        for (int i = 1; i < keys.Length; i++) length += Distance(keys[i-1], keys[i]);
        int edge = 0;
        double end = 0, segment = 0;
        for (int i = 0; i < points.Length; i += 2)
        {
            double at = length * i / (points.Length - 2);
            while (end < at && edge < keys.Length - 1)
            {
                segment = Distance(keys[edge], keys[edge+1]);
                end += segment;
                edge++;
            }
            var a = Layout.Center(keys[Math.Max(0, edge-1)]);
            var b = Layout.Center(keys[edge]);
            double t = segment == 0 ? 0 : (end-at)/segment;
            points[i] = (float)(b.x + (a.x-b.x)*t);
            points[i+1] = (float)(b.y + (a.y-b.y)*t);
        }
        return length;
    }

    internal string[] Swipe(string trace)
    {
        if (trace.Length < 3 || !neighbors.TryGetValue(trace[0], out var starts) ||
            !neighbors.TryGetValue(trace[^1], out var ends))
            return Array.Empty<string>();
        Span<float> actual = stackalloc float[32];
        double length = Sample(trace, actual);
        var scores = new List<(string word, double score)>();
        foreach (char start in starts)
        foreach (char end in ends)
        {
            if (!paths.TryGetValue((start,end),out var group)) continue;
            double endpoint = .10 * (Distance(start,trace[0]) + Distance(end,trace[^1]));
            foreach (var (word, bias, distance, model) in group)
            {
                double delta = Math.Abs(distance - length);
                if (delta > length * .55 + 1) continue;
                double error = 0;
                for (int i = 0; i < model.Length; i++)
                {
                    double diff = actual[i] - model[i];
                    error += diff * diff;
                    // Compare direction as well as position at each sample.
                    if (i >= 2)
                    {
                        double turn = diff - (actual[i-2] - model[i-2]);
                        error += .45 * turn * turn;
                    }
                    if (error >= 48) break;
                }
                if (error < 48) scores.Add((word, error/16 + delta*.05 + endpoint - bias));
            }
        }
        return scores.OrderBy(x => x.score).Select(x => x.word).Distinct().Take(4).ToArray();
    }
}



