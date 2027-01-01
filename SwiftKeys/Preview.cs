using System.Globalization;

namespace Astro.SwiftKeys;

// Keep the displayed window stationary while placing or dragging the caret.
// Character offsets in the editor are UTF-16. Hit targets are text elements.
internal sealed class Preview
{
    private string source;
    private int[] boundaries = { 0 };
    private int first, last;
    private float available;
    private Func<string,float> measure;
    private string visible = "";
    internal int Start => boundaries[first];
    internal int End => boundaries[last];
    internal float CaretGap(int index) => index == End && index > Start ? 2 : 0;

    private bool Fits(int from, int to) => from == to ||
        measure(source.Substring(boundaries[from],boundaries[to]-boundaries[from])) <= available;

    internal string Display(Editor edit, float width, Func<string,float> measureText)
    {
        available = width;
        measure = measureText;
        string text = edit.Value.Replace('\n','↵');
        if (source != text)
        {
            source = text;
            boundaries = StringInfo.ParseCombiningCharacters(source);
            Array.Resize(ref boundaries,boundaries.Length+1);
            boundaries[^1] = source.Length;
        }
        int caret = Array.BinarySearch(boundaries,edit.Caret);
        if (caret < 0) caret = ~caret;
        int end = boundaries.Length-1;
        first = Math.Min(first,caret);
        // When typing past the right edge, remove just enough whole text
        // elements to reveal the caret. Refill from the left after deletion.
        bool caretFits = Fits(first,caret);
        if (!caretFits || (first > 0 && Fits(first-1,end)))
        {
            int target = caretFits ? end : caret;
            int lo = caretFits ? 0 : first+1, hi = caretFits ? first-1 : caret;
            while (lo < hi)
            {
                int mid = (lo+hi)/2;
                if (Fits(mid,target)) hi = mid;
                else lo = mid+1;
            }
            first = lo;
        }
        last = caret;
        if (caret == end || Fits(first,end)) last = end;
        else while (last < end)
        {
            int mid = (last+end+1)/2;
            if (Fits(first,mid)) last = mid;
            else end = mid-1;
        }
        visible = source.Substring(Start,End-Start);
        return visible;
    }

    internal float CursorX(int index)
    {
        if (index <= Start) return 0;
        return Math.Min(available,measure(index >= End ? visible : visible.Substring(0,index-Start)));
    }

    internal int Hit(float x)
    {
        int lo = first, hi = last;
        while (lo < hi)
        {
            int mid = (lo+hi)/2;
            float split = (CursorX(boundaries[mid])+CursorX(boundaries[mid+1]))*.5f;
            if (x < split) hi = mid;
            else lo = mid+1;
        }
        return boundaries[lo];
    }

    internal int Scroll(int direction)
    {
        return direction < 0 ? boundaries[Math.Max(0,first-1)] : boundaries[Math.Min(last+1,boundaries.Length-1)];
    }
}
