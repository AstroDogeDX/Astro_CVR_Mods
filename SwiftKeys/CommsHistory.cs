namespace Astro.SwiftKeys;

// A short, in-memory history shared by the native ChatBox and TTS callback.
internal sealed class CommsHistory
{
    private readonly List<string> messages = new();
    private int cursor = -1;
    private Editor draft;
    private float world;

    internal void SetWorld(float joined)
    {
        if (world == joined) return;
        world = joined;
        Clear();
    }

    internal void Clear()
    {
        messages.Clear();
        StopBrowsing();
    }

    internal void StopBrowsing()
    {
        cursor = -1;
        draft = null;
    }

    internal bool Send(string text, Action<string> callback)
    {
        if (string.IsNullOrWhiteSpace(text) || callback == null) return false;
        callback(text);
        if (messages.Count == 0 || messages[0] != text) messages.Insert(0,text);
        if (messages.Count > 10) messages.RemoveAt(10);
        StopBrowsing();
        return true;
    }

    internal Editor Browse(Editor current, bool older)
    {
        int next = cursor + (older ? 1 : -1);
        if (next < -1 || next >= messages.Count) return current;
        if (cursor == -1) draft = current.Snapshot();
        cursor = next;
        if (cursor == -1)
        {
            var restored = draft;
            draft = null;
            return restored;
        }
        var recalled = new Editor("",current.Limit,current.Multiline) { AutoCapitalize = current.AutoCapitalize };
        recalled.Insert(messages[cursor]);
        return recalled;
    }
}
