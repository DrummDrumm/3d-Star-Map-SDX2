namespace SDX2_SystemMap;

/// <summary>
/// The two triggers, sampled once per game update so every binding read in that update sees the same edge.
/// Game-free so it can be tested.
/// </summary>
internal sealed class TriggerState
{
    private long at = -1;
    public bool Lt, Rt, LtWas, RtWas;

    /// <summary>Takes a new sample only when the update number has changed.</summary>
    public void Sample(long update, bool lt, bool rt)
    {
        if (update == at) return;
        at = update; LtWas = Lt; RtWas = Rt; Lt = lt; Rt = rt;
    }

    /// <summary>The update number has changed since the last sample.</summary>
    public bool Stale(long update) => update != at;

    public bool Down(string b) => b == "LT" ? Lt : Rt;
    public bool NewDown(string b) => b == "LT" ? Lt && !LtWas : Rt && !RtWas;
}
