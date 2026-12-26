namespace Avatar;

internal static partial class FriendlyRoundChecks
{
    internal static void RunRpsReunion()
    {
        DeviceEmoji.Clear();
        try
        {
            Register();
            foreach(bool decline in new[]{false,true})
            {
                var p=new Pair(1,1);
                p.Ready();
                var old=p.Round;
                for(int tick=0;tick<14;tick++){p.Render(1,3.15+.1*tick);p.Render(0,3.15+.1*tick);}
                var a=p.Render(0,4.73);
                var b=p.Render(1,4.73);
                var s=p.Space;
                int rolls=s.Rolls;
                s.Evaluate(p.Pets[0],p.Clock+6.2);
                s.Evaluate(p.Pets[1],p.Clock+40);
                if(old.Result(0)!=0 || old.Result(1)!=0 || a.Image.Expression!=2 || b.Image.Expression!=2 ||
                   s.Reacting || s.Rolls!=rolls || p.Pets.Any(w=>w.Thought.HandFrame!=null))
                    throw new Exception("a tie repeated without a fresh encounter");
                p.Pets[1].Place(Floor,1880,false);
                s.Evaluate(p.Pets[0],p.Clock+41);
                p.Pets[1].Place(Floor,1060,false);
                p.Clock+=42;
                p.Dice.NewMeeting();
                p.Dice.Answer=decline ? 0:.97;
                p.Start(1);
                var fresh=p.Round;
                if(fresh==old || fresh.Answer!=FriendlyAnswer.Waiting || s.Rolls!=rolls+1 || fresh.Result(1)!=null)
                    throw new Exception("a second meeting inherited the first result");
                p.Render(0,.3);p.Render(1,.3);
                p.Render(1,1.3);p.Render(0,1.3);
                if(fresh.Answer!=(decline ? FriendlyAnswer.Later:FriendlyAnswer.Play) || fresh.Scored)
                    throw new Exception("a tie forced the next invitation's answer");
            }
            Check(true,"a draw ends with two smiles and a new encounter asks again before playing");
        }
        finally{DeviceEmoji.Clear();}
    }

    internal static void RunRpsDeparture()
    {
        DeviceEmoji.Clear();
        try
        {
            Register();
            foreach(int first in new[]{0,1})
            foreach(string phase in new[]{"waiting","accepted","revealed","crossed"})
            {
                var p=new Pair();
                if(phase=="waiting")p.Start();else p.Ready();
                var round=p.Round;
                if(phase is "revealed" or "crossed"){p.Render(1,3.15);p.Render(0,3.15);}
                var s=p.Space;
                // Keep the original lane, desktop and support. No drag, hiding,
                // timer reset or support mismatch should be needed to part.
                p.Pets[1].Place(Floor,phase=="crossed" ? 650:1850,false);
                s.Evaluate(p.Pets[first],p.Clock+(phase=="waiting" ? .35:3.25));
                if(s.Reacting || round.Scored || p.Pets.Any(w=>s.RoundFor(w)!=null ||
                   w.Thought.HandFrame!=null || DeviceEmoji.IsHand(w.FriendlyMark)))
                    throw new Exception($"same-floor departure retained a round during {phase}, order {first}");
            }
            Check(true,"separation or lost facing cancels a game with neither cover nor an interrupted drag");
        }
        finally{DeviceEmoji.Clear();}
    }

    internal static void RunRpsTiming()
    {
        DeviceEmoji.Clear();
        try
        {
            Register();
            foreach(var (first,last,expected) in new[]{
                (5.15,5.45,true),(5.10,5.40,true),(5.15,5.44999,false),
                (5.05,5.40,true),(5.05,5.40001,false)})
            {
                var p=new Pair();
                p.Ready();
                var round=p.Round;
                foreach(double now in new[]{first,last})
                {
                    round.Advance(now,now-p.Clock);
                    round.Confirm(0,now,DeviceEmoji.Rock);
                    round.Confirm(1,now,DeviceEmoji.Scissors);
                }
                round.Advance(5.50,4.50);
                if(round.Scored!=expected || expected && (round.Result(0)!=1 || round.Result(1)!=-1))
                    throw new Exception($"hand display boundary {first:R} through {last:R} unexpectedly scored {round.Scored}");
            }
            Check(true,"exactly 300 ms visibility and 350 ms gap are inclusive, 10 microseconds outside still fails");
        }
        finally{DeviceEmoji.Clear();}
    }
}
