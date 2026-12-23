namespace TestTrailer.Camping;

// The roof may be opened deliberately between camps or by a nearby outdoor camp.
// A manual close during camp lasts until that camp ends.
internal sealed class TentIntent
{
    private bool manual, camp, suppressed;
    public bool Wants => manual || (camp && !suppressed);

    public void Camp(bool nearby)
    {
        if (camp == nearby) return;
        if (camp) manual = false;
        camp = nearby;
        suppressed = false;
    }

    public void Toggle()
    {
        if (Wants) Close();
        else { manual = true; suppressed = false; }
    }

    // It moves or leans: folded, and in a camp open again once it stands
    public void Moved() => manual = false;

    public void Close() { manual = false; suppressed = camp; }
}
