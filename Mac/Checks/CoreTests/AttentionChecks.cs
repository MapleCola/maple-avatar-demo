namespace Avatar;

internal static class AttentionChecks
{
    internal static void Run()
    {
        var cue=new AttentionCue();
        Checks.Check(!cue.Pending(0,0) && !cue.Decide(0,0) && cue.Notice(0,0) && cue.Pending(0,0),
            "attention accepts zero as a real event and timestamp only after notice");
        Checks.Check(!cue.Notice(0,1.9) && cue.NoticedAt==0 && cue.Pending(0,2) &&
            cue.Decide(0,2) && !cue.Decide(0,2) && !cue.Notice(0,3),
            "attention keeps a busy actor's cue for two seconds inclusive and decides once");
        Checks.Check(cue.Notice(-1,3) && !cue.Notice(-1,4.9) &&
            !cue.Pending(-1,Math.BitIncrement(5.0)) && !cue.Decide(-1,5) && !cue.Notice(-1,6),
            "attention cannot revive an expired cue by repeated samples or clock rewind");
        Checks.Check(cue.Notice(1,6) && cue.Notice(2,6) && !cue.Decide(1,6) && cue.Pending(2,6),
            "attention reconsiders only the current target even on a tied timestamp");
        cue.Dismiss();
        Checks.Check(cue.Id==2 && cue.NoticedAt==6 && !cue.Pending(2,6) && !cue.Notice(2,6),
            "attention dismissal suppresses the same event while it remains visible");
        cue.Forget();
        Checks.Check(!cue.Pending(2,6) && cue.Notice(2,1) && cue.Decide(2,1),
            "attention can notice a returning target after losing it");
        cue.Forget();
        Checks.Check(!cue.Notice(1,double.NaN) && !cue.Notice(1,double.NegativeInfinity) &&
            cue.Notice(long.MinValue,10) && !cue.Notice(2,9) && !cue.Pending(long.MinValue,9) &&
            !cue.Decide(long.MinValue,double.PositiveInfinity) && !cue.Notice(3,double.NaN) &&
            cue.Decide(long.MinValue,11),
            "attention rejects invalid clock samples without replacing or spending a valid cue");

        var space=new MeetingSpace(new Random(10));
        Walker Create(int lane)=>new(lane,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(lane));
        var first=Create(0);
        var second=Create(1);
        first.PointerCue.Notice(0,0);
        first.LedgeCue.Notice(0,0);
        first.PeerCue.Notice(0,0);
        second.PointerCue.Notice(0,0);
        Checks.Check(first.PointerCue.Decide(0,1) && first.LedgeCue.Pending(0,1) &&
            first.PeerCue.Pending(0,1) && second.PointerCue.Pending(0,1),
            "attention decisions are independent across senses and actors");
        first.ForgetAttention();
        Checks.Check(first.PointerCue.Notice(0,1) && !first.LedgeCue.Pending(0,1) &&
            !first.PeerCue.Pending(0,1) && second.PointerCue.Decide(0,1),
            "attention reset forgets all cues of just the manipulated actor");
    }
}
