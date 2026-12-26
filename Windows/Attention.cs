namespace Avatar;

// Each sense keeps only the latest event. A continuous observation never
// extends its lifetime or re-arms a decision. Forget on loss of the target.
internal struct AttentionCue
{
    internal const double Lifetime=2.0;
    internal long Id { get; private set; }
    internal double NoticedAt { get; private set; }
    private double lastTime;
    private bool known, consumed;

    private bool Advance(double now)
    {
        if(!double.IsFinite(now) || (known && now<lastTime))return false;
        lastTime=now;
        return true;
    }

    internal bool Notice(long id,double now)
    {
        if(!Advance(now) || (known && Id==id))return false;
        Id=id;
        NoticedAt=now;
        known=true;
        consumed=false;
        return true;
    }

    internal bool Pending(long id,double now) =>
        known && Id==id && !consumed && Advance(now) && now-NoticedAt<=Lifetime;

    // The caller rechecks eligibility before spending this decision.
    internal bool Decide(long id,double now)
    {
        if(!Pending(id,now))return false;
        Dismiss();
        return true;
    }

    internal void Dismiss()=>consumed=true;
    internal void Forget()=>this=default;
}

internal sealed partial class Walker
{
    internal AttentionCue PointerCue, LedgeCue, PeerCue;

    internal void ForgetAttention()
    {
        PointerCue.Forget();
        ForgetLedgeAndPeer();
    }

    private void InterruptForInput(double now)
    {
        // EndPointer dismisses the stop but keeps its identity. A complete
        // click between samples must not re-arm the same stationary cursor.
        EndPointer(now);
        ForgetLedgeAndPeer();
        LeaveVisit(now);
    }

    private void ForgetLedgeAndPeer()
    {
        LedgeCue.Forget();
        RememberedLedge=default;
        PeerCue.Forget();
    }
}
