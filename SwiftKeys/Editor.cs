using System.Globalization;

namespace Astro.SwiftKeys;

internal sealed class Editor
{
    internal string Value { get; private set; } = "";
    internal int Caret { get; private set; }
    private int anchor = -1;
    internal bool Selected => anchor >= 0 && anchor != Caret;
    internal int Start => Selected ? Math.Min(anchor,Caret) : Caret;
    internal int End => Selected ? Math.Max(anchor,Caret) : Caret;
    internal string CopyText => Selected ? Value.Substring(Start,End-Start) : Value;
    internal readonly int Limit;
    internal readonly bool Multiline;
    internal string[] Choices = Array.Empty<string>();
    private int replaceFrom;
    private bool typedLetter, automatic, completionSpace;
    internal bool HasCorrection { get; private set; }
    internal bool AutoCorrect, Comms;
    // Include automatic spaces in deletion, but only underline the letters.
    private int swipeFrom = -1;
    internal int UnderlineStart { get; private set; } = -1;
    internal int UnderlineLength { get; private set; }

    internal Editor Snapshot() => (Editor)MemberwiseClone();
    internal bool AutoCapitalize = true;
    private float lastSpace = float.NegativeInfinity;

    internal void TapSpace(float time)
    {
        if (time-lastSpace <= .35f && !Selected && Caret >= 2 && Value[Caret-1] == ' ' &&
            (char.IsLetterOrDigit(Value[Caret-2]) || ")]}\"'".Contains(Value[Caret-2])) &&
            (Limit <= 0 || Value.Length < Limit))
        {
            RemoveBefore(Caret-1);
            Insert(". ");
            return;
        }
        TypeKey(" ",false,false);
        lastSpace = time;
    }

    internal void Scrub(int steps)
    {
        ForgetSwipe();
        anchor = -1;
        var starts = StringInfo.ParseCombiningCharacters(Value);
        int index = Caret == Value.Length ? starts.Length : Array.BinarySearch(starts,Caret);
        index = Math.Clamp((index < 0 ? ~index : index)+steps,0,starts.Length);
        Caret = index == starts.Length ? Value.Length : starts[index];
    }

    internal bool SentenceStart
    {
        get
        {
            if (!AutoCapitalize) return false;
            for (int i = Start-1; i >= 0; i--)
            {
                char c = Value[i];
                if (c is '.' or '!' or '?' or '\n') return true;
                if (!char.IsWhiteSpace(c) && "\"'“”‘’([{".IndexOf(c) < 0) return false;
            }
            return true;
        }
    }

    internal bool Uppercase(bool shift, bool caps) => shift ^ (caps || SentenceStart);

    // Keep raw inserts (prefilled values, clipboard and restored text) verbatim.
    internal void TypeKey(string key, bool shift, bool caps)
    {
        string text = Layout.Character(key,shift,caps || SentenceStart);
        if (" .,!?;:\n".Contains(text)) ApplyCorrection(text.Length);
        if (completionSpace || (swipeFrom >= 0 && Caret == UnderlineStart+UnderlineLength+1 && Value[Caret-1] == ' '))
        {
            if (text == " ") { ForgetSwipe(); return; }
            // Some key legends (such as + and >) are Unicode symbols, not punctuation.
            char c = text[0];
            if ((!Comms || c != '@') && (c == '\n' || char.IsPunctuation(c) || (c <= 127 && char.IsSymbol(c))))
                RemoveBefore(Caret-1);
        }
        Insert(text);
        typedLetter = char.IsLetter(text[0]);
    }

    internal Editor(string value, int limit, bool multiline)
    {
        Limit = limit;
        Multiline = multiline;
        Insert(value ?? "");
        if (Caret > 0) anchor = 0;
    }

    internal void Select(int from, int to)
    {
        ForgetSwipe();
        anchor = Math.Clamp(from,0,Value.Length);
        Caret = Math.Clamp(to,0,Value.Length);
    }

    private void RemoveSelection()
    {
        int start = Start;
        if (Selected) Value = Value.Remove(start,End-start);
        Caret = start;
        anchor = -1;
    }

    internal void Insert(string s)
    {
        if (string.IsNullOrEmpty(s)) return;
        s = s.Replace("\r\n", "\n").Replace('\r', '\n');
        if (!Multiline) s = s.Replace('\n', ' ');
        if (Limit > 0)
        {
            int available = Limit - Value.Length + (End-Start);
            if (available <= 0) return;
            if (s.Length > available)
            {
                if (char.IsHighSurrogate(s[available-1])) available--;
                if (available == 0) return;
                s = s.Substring(0, available);
            }
        }
        ForgetSwipe();
        RemoveSelection();
        Value = Value.Insert(Caret, s);
        Caret += s.Length;
    }

    private void ForgetSwipe()
    {
        typedLetter = automatic = HasCorrection = completionSpace = false;
        lastSpace = float.NegativeInfinity;
        swipeFrom = UnderlineStart = -1;
        UnderlineLength = 0;
    }

    private void MarkSwipe(int from, int start, int length)
    {
        swipeFrom = from;
        UnderlineStart = start;
        UnderlineLength = length;
    }

    private void RemoveBefore(int start)
    {
        Value = Value.Remove(start,Caret-start);
        Caret = start;
        anchor = -1;
        ForgetSwipe();
    }

    internal void DeleteWords(int count)
    {
        if (count <= 0) return;
        if (Selected) { RemoveSelection(); return; }
        int start = Caret;
        if (swipeFrom >= 0)
        {
            start = swipeFrom;
            count--;
        }
        // Keep punctuation and contractions with their word. Never touch the suffix.
        while (count-- > 0 && start > 0)
        {
            while (start > 0 && char.IsWhiteSpace(Value[start-1])) start--;
            while (start > 0 && !char.IsWhiteSpace(Value[start-1])) start--;
            if (start > 0 && Value[start-1] == ' ') start--;
        }
        RemoveBefore(start);
    }

    internal void Move(int direction, bool delete = false)
    {
        if (delete && direction < 0 && swipeFrom >= 0)
        {
            RemoveBefore(swipeFrom);
            return;
        }
        ForgetSwipe();
        if (Selected)
        {
            if (delete) RemoveSelection();
            else Caret = direction < 0 ? Start : End;
            anchor = -1;
            return;
        }
        anchor = -1;
        int old = Caret;
        if (direction < 0 && Caret > 0)
            Caret = StringInfo.ParseCombiningCharacters(Value.Substring(0, Caret))[^1];
        if (direction > 0 && Caret < Value.Length)
            Caret += StringInfo.GetNextTextElement(Value, Caret).Length;
        if (!delete) return;
        int start = Math.Min(old, Caret);
        Value = Value.Remove(start, Math.Abs(old-Caret));
        Caret = start;
    }

    internal void Predict(Predictor predictor)
    {
        HasCorrection = automatic = false;
        replaceFrom = Predictor.WordStart(Value,Caret);
        Choices = predictor == null || Selected || (Caret < Value.Length && char.IsLetter(Value[Caret]))
            ? Array.Empty<string>() : predictor.Suggest(Value.Substring(0, Caret));
        if (SentenceStart)
            for (int i = 0; i < Choices.Length; i++)
                Choices[i] = char.ToUpperInvariant(Choices[i][0]) + Choices[i].Substring(1);
        else if (!AutoCapitalize)
            for (int i = 0; i < Choices.Length; i++)
                if (replaceFrom == Caret || char.IsLower(Value[replaceFrom]))
                    Choices[i] = Choices[i].ToLowerInvariant();
        if (!typedLetter || predictor == null || Selected || (Caret < Value.Length && !char.IsWhiteSpace(Value[Caret])) ||
            (replaceFrom > 0 && !char.IsWhiteSpace(Value[replaceFrom-1]) && "(\"".IndexOf(Value[replaceFrom-1]) < 0)) return;
        string fix = predictor.Correction(Value.Substring(replaceFrom,Caret-replaceFrom),Choices.Length > 0,out automatic);
        if (fix == null || (Limit > 0 && Value.Length-(Caret-replaceFrom)+fix.Length > Limit)) return;
        Choices = Choices.Prepend(fix).Distinct().Take(3).ToArray();
        HasCorrection = true;
    }

    internal void ApplyCorrection(int reserve)
    {
        if (!AutoCorrect || !HasCorrection || !automatic || Selected) return;
        string fix = Choices[0];
        if (Limit > 0 && Value.Length-(Caret-replaceFrom)+fix.Length+reserve > Limit) return;
        RemoveBefore(replaceFrom);
        Insert(fix);
    }

    internal bool Mention(IEnumerable<string> names)
    {
        if (Selected || Caret == 0) return false;
        int at = Value.LastIndexOf('@',Caret-1);
        if (at < 0 || (at > 0 && !char.IsWhiteSpace(Value[at-1]) && "([{".IndexOf(Value[at-1]) < 0)) return false;
        string prefix = Value.Substring(at+1,Caret-at-1);
        if (prefix.Length > 64 || prefix.Contains('\n')) return false;
        var matches = names.Where(n => !string.IsNullOrWhiteSpace(n) &&
                n.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
                (Limit <= 0 || Value.Length-prefix.Length+n.Length <= Limit))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n.Length).ThenBy(n => n,StringComparer.OrdinalIgnoreCase)
            .Take(3).Select(n => "@"+n).ToArray();
        if (matches.Length == 0 && prefix.Contains(' ')) return false;
        replaceFrom = at;
        HasCorrection = automatic = false;
        Choices = matches;
        return true;
    }

    private string WithSpace(string term) =>
        Caret == Value.Length || char.IsLetterOrDigit(Value[Caret]) ? term + " " : term;

    internal void Choose(int index)
    {
        if (index >= Choices.Length) return;
        string term = Choices[index];
        if (Limit > 0 && Value.Length - Caret + replaceFrom + term.Length > Limit) return;
        int from = swipeFrom;
        bool correction = from >= 0 && UnderlineStart == replaceFrom;
        Value = Value.Remove(replaceFrom, Caret-replaceFrom);
        Caret = replaceFrom;
        Insert(WithSpace(term));
        completionSpace = Caret > replaceFrom+term.Length;
        if (correction) MarkSwipe(from,replaceFrom,term.Length);
    }

    internal bool Swipe(Predictor predictor, string trace, bool upper, bool caps)
    {
        var results = predictor.Swipe(trace);
        if (results.Length == 0) return false;
        if (caps && upper) results = results.Select(x => x.ToUpperInvariant()).ToArray();
        else if (upper) results = results.Select(x => char.ToUpperInvariant(x[0]) + x.Substring(1)).ToArray();
        else if (!AutoCapitalize) results = results.Select(x => x.ToLowerInvariant()).ToArray();
        string space = !Selected && Caret > 0 && char.IsLetterOrDigit(Value[Caret-1]) ? " " : "";
        if (Limit > 0 && Value.Length-(End-Start) + space.Length + results[0].Length > Limit) return false;
        RemoveSelection();
        replaceFrom = Caret + space.Length;
        // The winner is already in the draft. Reserve all three keys for corrections.
        int used = Value.Length + space.Length;
        Choices = results.Skip(1).Where(word => Limit <= 0 || used + word.Length <= Limit).ToArray();
        int from = Caret;
        Insert(WithSpace(space + results[0]));
        MarkSwipe(from,replaceFrom,results[0].Length);
        return true;
    }
}

