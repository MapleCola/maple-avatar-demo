namespace Avatar;

// Uses the same three synthetic actors, image path and native hand acknowledgement
// as FriendlyRoundChecks. Changing the dragged lane must be enough to change the result.
internal static partial class FriendlyRoundChecks
{
    internal static void RunRpsDrag()
    {
        DeviceEmoji.Clear();
        try
        {
            Register();
            foreach(int first in new[]{0,1})
            foreach(bool tie in new[]{false,true})
            {
                var p=new Pair(0,tie ? 0:2,count:3);
                p.Ready();
                var round=p.Round;
                var s=p.Space;
                var outsider=p.Pets[2];
                var calls=p.Dice.Calls;
                p.Render(first,3.15);p.Render(1-first,3.15);
                if(!round.BothConfirmed(p.Clock+3.15) || !s.BeginDrag(outsider,outsider.X,p.Clock+3.2))
                    throw new Exception("third-lane drag fixture failed before the drag");
                for(int tick=1;tick<=13;tick++)
                {
                    double t=3.15+tick*.1;
                    s.Move(outsider,1900+tick);
                    var x=p.Render(first,t);
                    var y=p.Render(1-first,t);
                    if(!x.Decorated || !y.Decorated || x.Image.Feeling!=round.Sign(first,p.Clock+t) ||
                       y.Image.Feeling!=round.Sign(1-first,p.Clock+t) || !round.BothConfirmed(p.Clock+t) ||
                       !s.IsHeld(outsider) || s.RoundFor(outsider)!=null || s.RoundFor(p.Pets[0])!=round ||
                       s.RoundFor(p.Pets[1])!=round || round.Result(0)!=null || p.Dice.Calls!=calls)
                        throw new Exception($"another direct drag interrupted an untouched pair at {t:F2}, order {first}, tie {tie}");
                }
                p.Render(first,4.73);p.Render(1-first,4.73);
                s.Drop(outsider,1913,p.Clock+4.8);
                if(round.Result(0)!=(tie ? 0:1) || round.Result(1)!=(tie ? 0:-1) ||
                   round.Result(2)!=null || p.Pets.Any(a=>a.Thought.HandFrame!=null))
                    throw new Exception("an untouched pair lost its result or a third lane acquired a sign");
                s.Evaluate(p.Pets[first],p.Clock+6.2);
                if(s.Reacting || s.RoundFor(p.Pets[0])!=null || s.RoundFor(p.Pets[1])!=null)
                    throw new Exception("unrelated release unexpectedly started another round");
            }
            Check(true,"a third walker dragged away preserves a win or a tie through paired confirmation, both orders");

            foreach(string exit in new[]{"inviter","guest","all","cover","unconfirmed"})
            {
                var p=new Pair(count:3);
                p.Ready();
                var s=p.Space;
                var round=p.Round;
                p.Render(0,3.15);p.Render(1,3.15);
                int lane=exit switch {"inviter"=>round.Inviter,"guest"=>round.Guest,_=>2};
                var moving=p.Pets[lane];
                if(exit=="all")s.SetMove(true,p.Clock+3.2);
                else if(!s.BeginDrag(moving,moving.X,p.Clock+3.2))throw new Exception("failed drag control "+exit);
                if(lane==2 && exit!="all")
                {
                    s.Move(moving,1900);
                    p.Render(0,3.25);
                    var guest=p.Render(1,3.25,covered:exit=="cover",confirm:exit!="unconfirmed");
                    if(round.BothConfirmed(p.Clock+3.25) || guest.Decorated!=(exit=="unconfirmed"))
                        throw new Exception("a third drag bypassed the normal cover or native confirmation gate");
                    p.Render(0,3.35);
                }
                s.Evaluate(p.Pets[1],p.Clock+3.45);
                if(s.Reacting || round.Scored || p.Pets.Any(a=>a.Thought.HandFrame!=null ||
                   DeviceEmoji.IsHand(a.FriendlyMark)))throw new Exception("retained interrupted pair "+exit);
                if(exit=="all")s.SetMove(false,p.Clock+3.5);
                else s.Drop(moving,1900,p.Clock+3.5);
            }
            Check(true,"participant drag, global movement, physical cover and withheld host confirmation still cancel");
        }
        finally {DeviceEmoji.Clear();}
    }
}
