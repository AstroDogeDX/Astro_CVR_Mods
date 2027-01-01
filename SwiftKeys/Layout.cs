namespace Astro.SwiftKeys;

internal static class Layout
{
    internal const float Wide = 1.45f;

    internal const int Pitch = 78, RowHeight = 90;
    internal const string Normal = "`1234567890-=[]\\;',./";
    internal const string Upper = "~!@#$%^&*()_+{}|:\"<>?";
    internal static readonly string[] Rows = { "`1234567890-=", "qwertyuiop[]\\", "asdfghjkl;'", "zxcvbnm,./" };
    internal static readonly float[] Indent = { 0, 1.5f, 1.75f, 2.25f };

    internal static string SymbolHint(string key, bool shift)
    {
        if (shift || key?.Length != 1) return null;
        int index = Normal.IndexOf(key[0]);
        return index < 0 ? null : Upper[index].ToString();
    }

    internal static string Character(string id, bool shift, bool caps)
    {
        if (char.IsLetter(id[0])) return shift ^ caps ? id.ToUpperInvariant() : id;
        int index = Normal.IndexOf(id[0]);
        return shift && index >= 0 ? Upper[index].ToString() : id;
    }

    internal static (double x, double y) Center(char letter)
    {
        for (int row = 1; row < Rows.Length; row++)
        {
            int column = Rows[row].IndexOf(letter);
            if (column >= 0) return (column + Indent[row], (row-1) * (double)RowHeight / Pitch);
        }
        throw new ArgumentException("Unknown letter");
    }
}
