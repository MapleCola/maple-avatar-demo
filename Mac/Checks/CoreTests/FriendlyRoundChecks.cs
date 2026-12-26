using System.Windows;

namespace Avatar;

internal static partial class FriendlyRoundChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"friendly round "+label);
    private static readonly DesktopArea Area=new(new Rect(0,0,3200,1100),1);
    private static readonly WalkTrack Path=WalkTrack.Place(Area,new Rect(106,90,88,110),0,out _,true);
    private static readonly Corridor Floor=Corridor.For(Area,Path,false);

    // The first integers choose an ordinary encounter and a temporary
    // friendly bond. Subsequent integers choose just the two signs.
    private sealed class Draw(int left,int right):Random(883)
    {
        private int integers,reals;
        internal (int,int) Calls=>(integers,reals);
        internal double Invite,Answer=.97,Play;
        internal int FirstRoll;
        internal double? AtCorner;
        internal void NewMeeting(){ integers=reals=0; }
        public override int Next(int bound)=>(integers+++(AtCorner.HasValue ? 1:0)) switch {
            0=>FirstRoll,1=>0, 2=>left,3=>right,_=>base.Next(bound)
        };
        public override double NextDouble()=>(reals++-(AtCorner.HasValue ? 1:0)) switch {
            -1=>AtCorner!.Value,
            0=>Invite,1=>Answer,2=>Play,_=>base.NextDouble()
        };
    }

    private sealed class Desk:IEnvironmentSource, IDropSource
    {
        public Reading Read()=>new(Area,0);
        public DesktopArea? At(Point p)=>Area;
        public DesktopArea? Follow(nint id)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
    }

    private sealed class ReactionRoll(double value):Random(416)
    {
        public override double NextDouble()=>value;
    }

    private sealed class Pair
    {
        internal readonly Draw Dice;
        internal readonly MeetingSpace Space;
        internal readonly Walker[] Pets;
        internal readonly Frame[] Ordinary;
        internal readonly GreetingFrames[] Faces;
        internal int Requests;
        internal double Clock=1;
        internal FriendlyRound Round=>Space.RoundFor(Pets[0])??throw new Exception("no active game");

        internal Pair(int left=0,int right=2,bool portraits=true,int count=2,bool seatedFaces=true,double? reactionRoll=null)
        {
            Dice=new(left,right);
            Space=new(Dice);
            Space.Plan.Automatic=true;
            Space.Plan.SetAppearance(100,portraits);
            Space.Plan.SetHome(1,false);
            Pets=new Walker[count];Ordinary=new Frame[count];Faces=new GreetingFrames[count];
            for(int lane=0;lane<count;lane++)
            {
                var library=new Library();
                var faces=Faces[lane]=new GreetingFrames(new RestFrames(library));
                var stand=library.Groups[0][0];
                stand.Frame=Ordinary[lane]=Sample.Make(stand,lane);
                faces.Rest.Store(faces.Rest.Seat,Sample.Make(faces.Rest.Seat,lane));
                foreach(var slot in faces.Slots)slot.Frame=Sample.Make(slot,lane);
                foreach(var kind in Enum.GetValues<Greeting>())
                    if(seatedFaces && faces.SeatedSlot(kind) is {} seat)seat.Frame=Sample.Make(seat,lane);
                var p=Pets[lane]=new(lane,Space,faces,()=>Requests++,reactionRoll is {} roll ? new ReactionRoll(roll):new Random(416+lane));
                Space.Attach(p);
                p.Occluded=true;
                p.Advance(Floor,Path,default,false,0,0);
                p.Place(Floor,840+lane*220,false);
            }
            foreach(var p in Pets)p.Occluded=false;
        }

        internal void Start(int lane=0)=>Space.Evaluate(Pets[lane],Clock);

        internal void AtCorner(double chance)
        {
            Dice.AtCorner=chance;
            var scene=new Scene(new Desk());
            var trips=Pets.Select(p=>new Excursion(new Rect(106,90,88,110),p.Lane)).ToArray();
            for(int i=0;i<620;i++)
            {
                double now=i*.1;
                scene.Update(now);
                foreach(var pet in Pets)
                {
                    if(!pet.Corner.Update(trips[pet.Lane],scene,Area,pet,Ground.Of(Floor),false,
                        true,false,.1,now))continue;
                    pet.X=pet.Corner.Target;
                    pet.Corner.Arrive(now,true);
                    pet.LastSitting=true;
                }
            }
            foreach(var pet in Pets)pet.Life.Needs.Prime(.85,.06);
            Clock=62;
        }

        internal WalkResult Step(int lane,double time)
        {
            var p=Pets[lane];
            var act=p.Advance(Floor,Path,default,false,.025,Clock+time,false);
            return new(Path,act,new(Ground.Of(Floor),act.Center,Floor.Platform.Floor,TravelMode.Walking,0),
                false,act.Perched);
        }

        internal SpriteLayout Render(int lane,double time,bool covered=false,bool confirm=true)
        {
            var pet=Pets[lane];
            var motion=Step(lane,time);
            Rect? foreground=covered ? new Rect(0,0,Area.Work.Width,Area.Work.Bottom-Path.AnchorY):null;
            var draw=SpriteLayout.Plan(Area,motion,Ordinary[lane],motion.Picture(null),actor:pet,
                now:Clock+time,foreground:foreground);
            if(confirm && draw.Decorated && DeviceEmoji.IsHand(draw.Image.Feeling))
                pet.ConfirmFriendly(draw.Image,Clock+time);
            return draw;
        }

        internal void Ready()
        {
            Start();
            Render(0,.3);Render(1,.3);
            Render(1,1.3);Render(0,1.3);
            Render(0,2.3);Render(1,2.3);
            if(Round.Answer!=FriendlyAnswer.Play)throw new Exception("game fixture declined a game");
        }
    }

    private static void Register()
    {
        for(int k=1;k<DeviceEmoji.Count;k++)
        {
            byte[] pixels=new byte[DeviceEmoji.Bytes];
            for(int y=6;y<32;y++)for(int x=3;x<20;x++)
            {
                int offset=(DeviceEmoji.Side*y+x)*4;
                pixels[offset]=(byte)(17*k);
                pixels[offset+3]=255;
            }
            if(!DeviceEmoji.Set((ThoughtFeeling)k,pixels))throw new Exception("fixture tile rejected");
        }
    }

    private static void Choices()
    {
        var cold=new Pair();
        cold.Start();
        var question=cold.Render(0,.5);
        var quiet=cold.Render(1,.5);
        Check(cold.Round.Answer==FriendlyAnswer.Waiting && cold.Round.Result(0)==null &&
            !question.Decorated && question.Image.Expression==1 && !quiet.Decorated &&
            cold.Pets[1].VisibleReaction==null,"an invitation is not an acceptance");
        cold.Render(1,1.2);
        Check(!DeviceEmoji.HandsReady && cold.Round.Answer==FriendlyAnswer.Chat,
            "missing hand artwork offers conversation, never substitute art");

        Register();
        var blocked=new Pair();
        blocked.Start();
        blocked.Render(0,.45);
        blocked.Render(1,.45,covered:true);
        blocked.Render(0,1.25);
        Check(blocked.Round.Answer==FriendlyAnswer.Chat && blocked.Round.Result(0)==null &&
            !DeviceEmoji.IsHand(blocked.Render(0,3.2).Image.Feeling),
            "one covered seat favours a short chat before either sign can appear");
        var tired=new Pair();
        for(int i=0;i<26;i++)tired.Pets[1].Life.Needs.Hop();
        tired.Start(1);
        var refusal=tired.Render(1,1.3);
        Check(tired.Round.Answer==FriendlyAnswer.Later && !refusal.Decorated &&
            tired.Pets[1].VisibleReaction==Greeting.Flustered,
            "a tired friend declines even an otherwise accepted invitation");
        var watch=new Pair();
        watch.Dice.Answer=.17+.32*watch.Pets[1].Life.Needs.Fatigue;
        watch.Start();
        watch.Render(1,1.1);
        var look=watch.Render(1,2.2).Image;
        Check(watch.Round.Answer==FriendlyAnswer.Watch && !look.FaceEmote && look.Body==watch.Ordinary[1] &&
            look.Feeling==ThoughtFeeling.Curious && look.DreamArt==-1,
            "a spectator's curious symbol never borrows a flustered portrait");
        var occupied=new Pair();
        occupied.Pets[1].LastSitting=true;
        occupied.Dice.Answer=.35;
        occupied.Start();
        var sitting=occupied.Render(1,1.35);
        Check(occupied.Round.Answer==FriendlyAnswer.Later && sitting.Seated && sitting.Image.Art==7,
            "a seated guest answers in place without borrowing a standing body");

        var chat=new Pair();
        chat.Dice.Invite=.999;
        chat.Dice.Play=.999;
        chat.Start(1);
        chat.Render(0,1.2);
        var a=chat.Render(1,2.35);var b=chat.Render(0,2.35);
        var overlap=chat.Render(1,2.9);var reply=chat.Render(0,2.9);
        var c=chat.Render(0,3.42);var d=chat.Render(1,3.42);
        Check(chat.Round.Inviter==1 && chat.Round.Answer==FriendlyAnswer.Chat &&
            a.Image.Expression==5 && !a.Decorated && !b.Decorated && b.Image.Expression==0 &&
            overlap.Image==a.Image && reply.Image==c.Image &&
            c.Image.Expression==1 && !c.Decorated && !d.Decorated && d.Image.Expression==0 &&
            chat.Round.Result(1)==null && chat.Requests==0,"chat briefly overlaps actual faces without repeating them overhead");

        var legacy=new Pair();
        legacy.Space.Plan.Automatic=false;
        legacy.Space.SetPair(0,1,Bond.Rival,NoticeRange.Normal);
        legacy.Start();
        Check(legacy.Space.Reacting && legacy.Space.RoundFor(legacy.Pets[0])==null &&
            legacy.Pets.All(p=>p.Reaction==Greeting.Glare),"manual relationships retain their ordinary greeting");
    }

    private static void Hands()
    {
        int[,] outcomes={{0,-1,1},{1,0,-1},{-1,1,0}};
        ThoughtFeeling[] signs=[DeviceEmoji.Rock,DeviceEmoji.Paper,DeviceEmoji.Scissors];
        foreach(bool reverse in new[]{true,false})
        for(int i=0;i<3;i++)for(int j=0;j<3;j++)
        {
            var p=new Pair(i,j,portraits:!reverse);
            p.Pets[0].Trait=reverse ? Temper.Calm:Temper.Lively;
            p.Pets[1].Trait=reverse ? Temper.Lively:Temper.Calm;
            p.Ready();
            var round=p.Round;
            var before=p.Pets.Select(w=>w.X).ToArray();
            if(p.Render(0,3.05).Decorated || p.Render(1,3.05).Decorated)throw new Exception("premature hands");
            Frame?[] previous=[null,null];
            for(int tick=0;tick<14;tick++)
            {
                double time=3.15+tick*.1;
                for(int step=0;step<2;step++)
                {
                    int lane=reverse ? 1-step:step;
                    var hand=p.Render(lane,time).Image;
                    if(hand.Feeling!=signs[lane==0 ? i:j] || hand.FaceEmote || hand.DreamArt!=-1 ||
                       hand.ThoughtArt!=-1 || hand.Body!=p.Ordinary[lane] || round.Result(lane)!=null ||
                       previous[lane]!=null && previous[lane]!=hand || p.Pets[lane].X!=before[lane])
                        throw new Exception($"wrong reveal for {i}/{j} lane {lane}");
                    previous[lane]=hand;
                }
            }
            for(int lane=0;lane<2;lane++)
            {
                var result=p.Render(lane,4.73).Image;
                int expected=lane==0 ? outcomes[i,j]:outcomes[j,i];
                var feeling=expected switch {1=>ThoughtFeeling.Cheer, -1=>ThoughtFeeling.Surprise, _=>ThoughtFeeling.Joy};
                int expression=expected switch {1=>9, -1=>5, _=>2};
                if(round.Result(lane)!=expected || result!=result.Body || result.Feeling!=ThoughtFeeling.None ||
                    result.Expression!=expression || result.DreamArt!=-1 || p.Pets[lane].Thought.HandFrame!=null ||
                    p.Pets[lane].Thought.Recent(6).Feeling!=feeling)
                    throw new Exception($"wrong result for {i}/{j} lane {lane} wanted {expected} got {round.Result(lane)}");
            }
            p.Space.Evaluate(p.Pets[0],7.2);
            if(p.Space.Reacting || p.Space.RoundFor(p.Pets[1])!=null || p.Requests!=0)
                throw new Exception("game did not release both actors");
        }
        Check(true,"nine hand combinations in both callback orders, cached signs then one result per actor");
    }

    private static void DeclineInTurns()
    {
        foreach(bool seated in new[]{false,true})
        foreach(int inviter in new[]{0,1})
        foreach(int first in new[]{0,1})
        {
            var p=new Pair();
            if(seated)p.AtCorner(.04);
            p.Dice.Invite=inviter==0 ? 0:.999;
            p.Dice.Answer=0;
            p.Start();
            var offer=p.Round;
            int declined=0,acknowledged=0,pause=0,ended=0;
            for(int tick=0;tick<=130;tick++)
            {
                double t=tick/40.0;
                var a=p.Render(first,t);
                var b=p.Render(1-first,t);
                if(tick<40)continue;
                if(!p.Space.Reacting){ended=tick;break;}
                var guest=first==inviter ? b:a;
                var host=first==inviter ? a:b;
                if(guest.Image.Expression==5 && host.Image.Expression==0 && acknowledged==0)declined++;
                else if(host.Image.Expression==2 && guest.Image.Expression==0 && pause>=4)acknowledged++;
                else if(host.Image.Expression==0 && guest.Image.Expression==0)
                {
                    if(declined>0 && acknowledged==0)pause++;
                }
                else throw new Exception($"refusal order at tick {tick}, seated={seated}, inviter={inviter}, " +
                    $"first={first}, guest={guest.Image.Expression}, host={host.Image.Expression}");
            }
            if(offer.Inviter!=inviter || offer.Answer!=FriendlyAnswer.Later ||
               declined is <32 or >60 || acknowledged is <32 or >60 ||
               ended is <121 or >123 || offer.Result(0)!=null)
                throw new Exception($"incomplete refusal ({declined}, {pause}, {acknowledged}, end {ended})");
        }
        Check(true,"seated and standing guests finish declining before either inviter smiles");
    }

    private static void OptionalReplies()
    {
        foreach(var (portraits,roll) in new[]{(true,.15),(true,.82),(false,.15)})
        {
            var p=new Pair(portraits:portraits,reactionRoll:roll);
            var rest=p.Faces[1].Rest;
            var tears=rest.NextReaction()!;
            rest.Store(tears,Sample.Make(tears));
            var fire=rest.NextReaction()!;
            // A stand-in distinct from the neutral robot for the E07 slot.
            rest.Store(fire,Sample.Make(new Slot(Motion.All[0],0,"E06.2")));
            p.Start();
            p.Render(0,.3);p.Render(1,.3);
            var answer=p.Render(1,1.3);
            var again=p.Render(1,1.55);
            bool extra=portraits && roll<.42;
            if(answer.Decorated || answer.Image.Expression!=(extra ? 7:2) || answer.Image!=again.Image ||
               p.Round.Answer!=FriendlyAnswer.Play)throw new Exception("unstable challenge face");
            p.Render(0,1.55);p.Render(0,2.3);p.Render(1,2.3);
            for(int i=0;i<14;i++)
            {
                double time=3.15+i*.1;
                if(p.Render(0,time).Image.Feeling!=DeviceEmoji.Rock ||
                   p.Render(1,time).Image.Feeling!=DeviceEmoji.Scissors)
                    throw new Exception("optional face replaced a game sign");
            }
            var loss=p.Render(1,4.7).Image;
            Check(p.Round.Result(1)==-1 && loss.Expression==(extra ? 3:5) &&
                loss==loss.Body && loss.Feeling==ThoughtFeeling.None &&
                p.Pets[1].Thought.Recent(6).Feeling==(extra ? ThoughtFeeling.None:ThoughtFeeling.Surprise) &&
                p.Requests==0,"the acceptance and loss each keep their optional standing face for a whole reply");
        }
    }

    private static void ColdStanding()
    {
        foreach(bool useFaces in new[]{false,true})
        {
            var pair=new Pair(portraits:useFaces);
            var missing=pair.Faces[0].Slots[(int)Greeting.Wink];
            missing.Frame=null;
            missing.Duplicate="A00.0";
            pair.Start();
            var offer=pair.Render(0,.23);
            Check(offer.Image.Feeling==ThoughtFeeling.Wink && offer.Image.FaceEmote==useFaces &&
                offer.Image.Body==pair.Ordinary[0] && !pair.Render(1,.23).Decorated &&
                !pair.Render(0,.5,covered:true).Decorated && pair.Requests==0,
                "a missing standing wink uses a local fallback without moving either player");
        }
    }

    private static void ColdSeats()
    {
        foreach(bool portraits in new[]{false,true})
        foreach(int inviter in new[]{0,1})
        foreach(int first in new[]{0,1})
        {
            var p=new Pair(portraits:portraits,seatedFaces:false);
            p.AtCorner(.04);
            p.Dice.Invite=inviter==0 ? 0:.999;
            p.Dice.Answer=0;
            p.Start();
            var offer=p.Round;
            var x=p.Pets.Select(a=>a.X).ToArray();
            int invited=0,declined=0,acknowledged=0,ended=0;
            for(int tick=0;tick<=130;tick++)
            {
                double t=tick/40.0;
                var a=p.Render(first,t);
                var b=p.Render(1-first,t);
                if(!p.Space.Reacting){ended=tick;break;}
                var guest=first==inviter ? b:a;
                var host=first==inviter ? a:b;
                if(!host.Seated || !guest.Seated || host.Image.Art!=7 || guest.Image.Art!=7 ||
                   p.Pets[0].X!=x[0] || p.Pets[1].X!=x[1] ||
                   host.Image.Expression!=0 || guest.Image.Expression!=0 || (host.Decorated && guest.Decorated) ||
                   host.Decorated && host.Image.FaceEmote!=portraits || guest.Decorated && guest.Image.FaceEmote!=portraits)
                    throw new Exception($"bad cold seat at {tick}, {host.Image.Feeling}/{guest.Image.Feeling}");
                if(host.Image.Feeling==ThoughtFeeling.Wink && tick<40)invited++;
                else if(guest.Image.Feeling==ThoughtFeeling.Surprise && tick>=40 && tick<75)declined++;
                else if(host.Image.Feeling==ThoughtFeeling.Joy && tick>=80 && tick<115)acknowledged++;
                else if(host.Decorated || guest.Decorated)throw new Exception($"wrong cold reply at {tick}");
            }
            if(offer.Answer!=FriendlyAnswer.Later || offeredInvalid())
                throw new Exception($"incomplete cold reply ({invited}, {declined}, {acknowledged}, end {ended}, requests {p.Requests})");
            bool offeredInvalid()=>offer.Inviter!=inviter || invited is <30 or >34 || declined is <32 or >35 ||
                acknowledged is <32 or >35 || ended is <121 or >123 || offer.Result(0)!=null || p.Requests!=0;
        }
        var covered=new Pair(seatedFaces:false);
        covered.AtCorner(.04);
        covered.Start();
        var quiet=covered.Render(0,.4,covered:true);
        Check(quiet.Seated && quiet.Image.Art==7 && !quiet.Decorated && covered.Requests==0,
            "unavailable seated faces use one cached portrait or device emoji, respecting foreground cover");
    }

    private static void ResumeBeforeReveal()
    {
        ThoughtFeeling[] signs=[DeviceEmoji.Rock,DeviceEmoji.Paper,DeviceEmoji.Scissors];
        int[,] outcomes={{0,-1,1},{1,0,-1},{-1,1,0}};
        foreach(bool seated in new[]{false,true})
        foreach(int first in new[]{0,1})
        foreach(int hidden in new[]{0,1})
        foreach(double start in new[]{1.05,2.9})
        for(int cover=0;cover<4;cover++)
        {
            // Spread all nine sign combinations over the cover cases.
            int left=cover%3,right=(first+2*hidden)%3;
            var p=new Pair(left,right);
            if(seated)p.AtCorner(.04);
            p.Dice.Invite=first==0 ? 0:.999;
            p.Start();
            var a=p.Pets[0];var b=p.Pets[1];var s=p.Space;
            void Tick(double t)
            {
                p.Render(first,t);
                p.Render(1-first,t);
            }
            Tick(.3);Tick(1.025);
            var round=p.Round;
            if(round.Answer!=FriendlyAnswer.Play)throw new Exception("missing accepted offer");
            var draws=(s.Encounters,s.Rolls,s.Count,s.CornerGreetings,p.Dice.Calls);
            var x=(a.X,b.X);
            if(start>2)Tick(2.3);
            var blocked=p.Pets[hidden];
            blocked.Occluded=cover==0;
            blocked.PassingBehind=cover is 1 or 3;
            blocked.PartialCover=cover>=2 ? 85:0;
            if(seated)
            {
                // The real walk updates its corner before evaluating the pair.
                var scene=new Scene(new Desk());
                scene.Update(p.Clock+start);
                var trip=new Excursion(new Rect(106,90,88,110),hidden);
                if(!blocked.Corner.Update(trip,scene,Area,blocked,Ground.Of(Floor),false,true,false,.025,p.Clock+start) ||
                   !blocked.Corner.Seated)throw new Exception("cover cleared the occupied seat");
            }
            for(int k=0;k<20;k++)
            {
                double t=start+k*.025;
                for(int i=0;i<2;i++)
                {
                    int lane=i==0 ? first:1-first;
                    var draw=p.Render(lane,t);
                    if(!round.Paused || draw.Decorated || draw.Seated!=seated || s.RoundFor(p.Pets[lane])!=round ||
                       (a.X,b.X)!=x || a.PeerCue.Id!=0 || b.PeerCue.Id!=0 ||
                       round.Scored || a.Thought.HandFrame!=null || b.Thought.HandFrame!=null)
                        throw new Exception($"broken pause, cover={cover} lane={lane} hidden={hidden} seated={seated} t={t}");
                }
            }
            blocked.Occluded=blocked.PassingBehind=false;
            blocked.PartialCover=0;
            const double delay=.5;
            Tick(start+delay);
            if(round.Paused || Math.Abs(round.PauseTime-delay)>1e-8 || s.Other(a)!=b || s.Other(b)!=a)
                throw new Exception("the same pair did not resume in place");
            if(start<2)Tick(2.3+delay);
            if(p.Render(0,3.05+delay).Decorated || p.Render(1,3.05+delay).Decorated ||
               p.Round!=round || !s.IsReacting(b) || round.Answer!=FriendlyAnswer.Play)
                throw new Exception("the time under cover advanced the reveal or replaced the pair");
            for(int k=0;k<14;k++)
            {
                double t=3.15+delay+k*.1;
                for(int i=0;i<2;i++)
                {
                    int lane=i==0 ? first:1-first;
                    var draw=p.Render(lane,t);
                    var expected=signs[lane==round.Inviter ? left:right];
                    if(draw.Image.Feeling!=expected || draw.Seated!=seated || round.Result(lane)!=null ||
                       round.BothConfirmed(p.Clock+t)!=(i==1))
                        throw new Exception($"changed sign or mixed confirmations, lane={lane} t={t}");
                }
            }
            Tick(4.73+delay);
            if(round.Result(round.Inviter)!=outcomes[left,right] || round.Result(round.Guest)!=outcomes[right,left] ||
               draws!=(s.Encounters,s.Rolls,s.Count,s.CornerGreetings,p.Dice.Calls) ||
               (a.X,b.X)!=x || p.Requests!=0 || a.PeerCue.Id!=0 || b.PeerCue.Id!=0)
                throw new Exception("replayed a draw or scored a different hand");
            s.Evaluate(a,p.Clock+6.0+delay);
            if(!s.Reacting)throw new Exception("lost the remaining response interval");
            s.Evaluate(b,p.Clock+6.1+delay);
            if(s.Reacting || a.PeerCue.Id!=0 || b.PeerCue.Id!=0 ||
               a.Thought.HandFrame!=null || b.Thought.HandFrame!=null)
                throw new Exception("resumed encounter retained a cue or hand");
        }
        Check(true,"short body cover before the reveal preserves both players, signs, remaining time and one outcome");
    }

    private static void WaitForHeadroom()
    {
        foreach(int hidden in new[]{0,1})
        {
            var p=new Pair();
            p.Ready();
            var round=p.Round;
            var calls=p.Dice.Calls;
            // Both bodies remain completely visible. Only the headroom
            // for the guest or the inviter is temporarily occupied.
            p.Render(hidden,3.08,covered:true);
            p.Render(1-hidden,3.08);
            if(!round.Paused || p.Render(1-hidden,3.2).Decorated || p.Render(hidden,3.2,true).Decorated)
                throw new Exception("a private sign was exposed while its partner had no headroom");
            p.Render(1-hidden,3.45);p.Render(hidden,3.45);
            p.Render(0,3.46);p.Render(1,3.46);
            var a=p.Render(0,3.56);var b=p.Render(1,3.56);
            if(round.Paused || p.Round!=round || calls!=p.Dice.Calls ||
                a.Image.Feeling!=DeviceEmoji.Rock || b.Image.Feeling!=DeviceEmoji.Scissors ||
                !round.BothConfirmed(p.Clock+3.56))
                throw new Exception("the original sign pair did not resume after headroom returned");
        }
        Check(true,"a brief hand-only obstruction before disclosure preserves the private choices");
    }

    private static void SharedHandSpace()
    {
        foreach(int separation in new[]{34,220})
        foreach(bool reverse in new[]{false,true})
        {
            var p=new Pair(count:4);
            p.Pets[2].X=p.Pets[1].X+separation;
            p.Pets[3].X=p.Pets[2].X+220;
            FriendlyRound Accept(int side)
            {
                p.Dice.NewMeeting();
                p.Start(side);
                p.Render(side,.3);p.Render(side^1,.3);
                p.Render(side,1.1);
                return p.Space.RoundFor(p.Pets[side])??throw new Exception("missing hand-space fixture");
            }
            int first=reverse ? 3:0;
            var old=Accept(first);
            p.Clock+=1.2;
            var current=Accept(3-first);
            if(old.Answer!=FriendlyAnswer.Play || current.Answer!=(separation==34 ?
                FriendlyAnswer.Chat:FriendlyAnswer.Play))
                throw new Exception($"hand-space conflict gap={separation} first={first}");
        }
        Check(true,"only the later pair chats when the two private hand positions overlap");
    }

    private static void RestingHands()
    {
        var p=new Pair();
        p.Start();
        var raised=Sample.Make(new Slot(Motion.All[0],1));
        var still=p.Ordinary[0];
        double headroom=Area.Work.Bottom+(still.Bounds.Y-200-57)*Path.Scale;
        var frame=new Rect(0,Area.Work.Top,Area.Work.Width,headroom-1);
        var invite=p.Step(0,.42);
        SpriteLayout.Plan(Area,invite,raised,invite.Picture(null),actor:p.Pets[0],now:p.Clock+.42,foreground:frame);
        p.Render(1,.42);
        p.Render(0,1.2);
        Check(raised.Bounds.Y<still.Bounds.Y && p.Round.Answer==FriendlyAnswer.Play,
            "a bobbing invitation uses the stationary reveal pose when measuring headroom");
    }

    private static void ChatVariety()
    {
        var faces=new HashSet<(int,int)>();
        foreach(double willingness in new[]{.44,.60,.79,.97})
        {
            var p=new Pair();
            p.Pets[1].Life.Needs.Prime(.9,.03);
            p.Dice.Answer=willingness;
            p.Dice.Play=.999;
            p.Start();
            p.Render(1,1.2);
            var x=p.Render(0,2.4);
            var lead=p.Render(0,2.9);var reply=p.Render(1,2.9);
            var y=p.Render(1,3.4);
            if(p.Round.Answer!=FriendlyAnswer.Chat || x.Image.Expression==0 || y.Image.Expression==0 ||
                lead.Image!=x.Image || reply.Image!=y.Image ||
                p.Render(1,3.5).Image.Expression!=y.Image.Expression)
                throw new Exception("a pair lost its response or redrew a face within a turn");
            faces.Add((x.Image.Expression,y.Image.Expression));
        }
        Check(faces.Count>=3,"a chat can be quiet, playful or surprised without rerolling the answer");
    }

    private static void CancelPausedGame()
    {
        foreach(string reason in new[]{"late","timeout","cumulative","drag","press","replacement",
            "facing","distance","support","mode","disabled","menu","air"})
        {
            var p=new Pair();
            p.Ready();
            var a=p.Pets[0];var b=p.Pets[1];var s=p.Space;var round=p.Round;
            double now=p.Clock+2.5;
            b.Occluded=true;
            s.Evaluate(a,now);
            if(!round.Paused || s.RoundFor(a)!=round || s.RoundFor(b)!=round)
                throw new Exception("missing pause before "+reason);
            switch(reason)
            {
                case "late": now+=1.201;break;
                case "timeout":now+=1.3;s.Evaluate(b,now);break;
                case "cumulative":
                    b.Occluded=false;s.Evaluate(a,now+.6);
                    b.Occluded=true;s.Evaluate(b,now+.7);
                    now+=1.301;
                    break;
                case "drag":
                    b.Occluded=false;s.Evaluate(a,now+.03);
                    b.Occluded=true;s.Evaluate(b,now+.06);
                    if(!round.Paused || !s.BeginDrag(a,a.X,now+.1))throw new Exception("missed direct grip");
                    s.Drop(a,1840,now+.2);break;
                case "press":a.Press(now+.1);a.ReleasePress();break;
                case "replacement":
                    // Replace this exact lane at the old X, without reusing the old walker.
                    double x=b.X;
                    var other=new Walker(1,s,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(843));
                    s.Attach(other);
                    other.Occluded=true;
                    other.Advance(Floor,Path,default,false,0,now+.1);
                    other.Place(Floor,x,false);
                    other.Occluded=false;
                    if(s.RoundFor(other)!=null || other.Reaction!=null || other.PeerCue.Id!=0)
                        throw new Exception("replacement inherited a hidden partner");
                    break;
                // Keep positions and distance identical. Turn just one actor away.
                case "facing":a.Greet(false,now+.1,1,Bond.Friend);break;
                case "distance":b.X=a.X+s.NoticeDistance(a,b)+5;break;
                case "support":b.Place(Floor with {Right=2000},b.X,false);break;
                case "mode":s.Plan.Choose(DayMode.Work,null,now+.1);break;
                case "disabled":b.Options=b.Options with {Lifestyle=Intensity.Off};break;
                case "menu":a.BeginMenu();break;
                case "air":b.Place(Floor,b.X,true);break;
            }
            if(reason is not ("late" or "timeout" or "cumulative"))now+=.3;
            b.Occluded=false;
            s.Evaluate(a,now);
            if(s.RoundFor(a)==round || s.RoundFor(b)==round || round.Scored ||
               (reason!="replacement" && s.Reacting) ||
               a.Thought.HandFrame!=null || b.Thought.HandFrame!=null ||
               a.FriendlyMark!=ThoughtFeeling.None || b.FriendlyMark!=ThoughtFeeling.None ||
               reason=="drag" && a.X!=1840)
                throw new Exception("an abandoned game resumed after "+reason);
        }
        Check(true,"expired, interrupted, replaced or turned-away pairs cannot resume a hidden game");
    }

    private static void CoverBoundary()
    {
        var p=new Pair();
        p.Ready();
        var a=p.Pets[0];var b=p.Pets[1];var s=p.Space;var round=p.Round;
        // Two covers of different players count against one 1.2 s limit.
        b.Occluded=true;s.Evaluate(a,p.Clock+2.4);
        b.Occluded=false;s.Evaluate(b,p.Clock+3.0);
        a.PassingBehind=true;s.Evaluate(b,p.Clock+3.2);
        a.PassingBehind=false;s.Evaluate(a,p.Clock+3.8);
        if(round.Paused || Math.Abs(round.PauseTime-1.2)>1e-8 ||
           p.Render(0,4.25).Decorated || p.Render(1,4.25).Decorated ||
           p.Render(0,4.35).Image.Feeling!=DeviceEmoji.Rock ||
           p.Render(1,4.35).Image.Feeling!=DeviceEmoji.Scissors || !round.BothConfirmed(p.Clock+4.35))
            throw new Exception("the pair lost its choices at the cover limit");
        // As soon as hands have appeared, even a single hidden tick ends play.
        b.PartialCover=85;
        s.Evaluate(a,p.Clock+4.36);
        b.PartialCover=0;
        s.Evaluate(b,p.Clock+4.37);
        if(s.Reacting || round.Scored || a.Thought.HandFrame!=null || b.Thought.HandFrame!=null)
            throw new Exception("replayed a hand that had already appeared");
        var waiting=new Pair();
        waiting.Start();
        waiting.Render(0,.4);
        waiting.Pets[1].Occluded=true;
        waiting.Space.Evaluate(waiting.Pets[0],waiting.Clock+.5);
        Check(!waiting.Space.Reacting,"only an accepted, still private game may wait through short cover");
    }

    private static void Interrupted()
    {
        foreach(string reason in new[]{"bubble","host","clock","duplicate","old","skip","partial",
            "drag","selection","menu","support","mode","hide","disabled"})
        {
            var p=new Pair();
            p.Ready();
            var a=p.Pets[0];var b=p.Pets[1];var round=p.Round;
            var first=p.Render(0,3.2).Image;
            if(first.Feeling!=DeviceEmoji.Rock)throw new Exception("missing opening hand");
            switch(reason)
            {
                case "bubble":
                    if(p.Render(1,3.2,true).Decorated)throw new Exception("hand painted through foreground");
                    break;
                case "host":p.Render(1,3.2,confirm:false);break;
                case "clock":p.Render(1,3.21);break;
                case "duplicate":a.ConfirmFriendly(first,4.2);break;
                case "old":p.Render(1,3.2,confirm:false);b.ConfirmFriendly(first,4.2);break;
                case "skip":p.Render(1,3.2);break;
                case "partial":b.PartialCover=85;break;
                case "drag":p.Space.BeginDrag(b,b.X,4.2);p.Space.Move(b,1840);p.Space.Drop(b,1840,4.21);break;
                case "selection":p.Space.Detach(b);break;
                case "menu":b.BeginMenu();break;
                case "support":b.Place(Floor with {Right=2000},b.X,false);break;
                case "mode":p.Space.Plan.Choose(DayMode.Work,null,4.2);break;
                case "hide":b.PassingBehind=true;break;
                case "disabled":b.Options=b.Options with {Lifestyle=Intensity.Off};break;
            }
            p.Render(0,reason=="skip" ? 4.75:3.25);
            p.Space.Evaluate(a,5.9);
            if(round.Result(0)!=null || round.Result(1)!=null || p.Space.Reacting ||
               a.Thought.HandFrame!=null || b.Thought.HandFrame!=null ||
               a.FriendlyMark!=ThoughtFeeling.None || b.FriendlyMark!=ThoughtFeeling.None ||
               reason=="drag" && b.X!=1840)
                throw new Exception("a broken pair was scored, retained or pulled back: "+reason);
        }
        Check(true,"hidden, interrupted, stale and unmatched reveals leave no outcome or retained hand");
    }

    private static void Watcher()
    {
        var p=new Pair(count:3);
        p.Ready();
        var observer=p.Pets[2];
        double x=observer.X;
        var standing=new WalkResult(Path,new(x,0,new Pose(0,true,0),null),
            new(Ground.Of(Floor),x,Floor.Platform.Floor,TravelMode.Walking,0),false,false);
        var moving=standing with {Action=standing.Action with {Pose=new Pose(4,true,0)}};
        bool walked=observer.FriendlyGlance(moving,3.25)==moving;
        var glance=observer.FriendlyGlance(standing,3.3);
        Check(walked && !glance.Action.Pose.Right && glance.Action.Center==x && observer.X==x &&
            !p.Space.IsReacting(observer) && observer.FriendlyGlance(standing,4.7)==standing,
            "a stationary third friend can look over once without stopping a walk or joining the pair");
    }

    private static void WatchVisibility()
    {
        static bool Looks(Pair p,double time)
        {
            var observer=p.Pets[2];
            var pose=new WalkResult(Path,new(observer.X,0,new Pose(0,true,0),null),
                new(Ground.Of(Floor),observer.X,Floor.Platform.Floor,TravelMode.Walking,0),false,false);
            return !observer.FriendlyGlance(pose,p.Clock+time).Action.Pose.Right;
        }
        foreach(int lane in new[]{0,1})
        foreach(string reason in new[]{"covered","behind","partial","air","support"})
        {
            var p=new Pair(count:6);
            p.Ready();
            var player=p.Pets[lane];
            switch(reason)
            {
                case "covered":player.Occluded=true;break;
                case "behind":player.PassingBehind=true;break;
                case "partial":player.PartialCover=85;break;
                case "air":player.Place(Floor,player.X,true);break;
                case "support":player.Place(Floor with {Right=2000},player.X,false);break;
            }
            // The observer may be ticked before the pair can cancel the game.
            if(Looks(p,2.4) || p.Round.Spectator!=null)
                throw new Exception($"hidden player {lane} ({reason}) drew an observer");
        }
        Check(true,"both players must be visible on the observer's support before looking");

        foreach(bool deferred in new[]{false,true})
        foreach(bool early in new[]{false,true})
        foreach(bool covered in new[]{false,true})
        for(int order=0;order<=2;order++)
        {
            var p=new Pair(count:6);
            p.Ready();
            if(early && !Looks(p,2.85))throw new Exception("missed the wind-up");
            for(int tick=0;tick<3;tick++)
            {
                double time=3.15+.05*tick;
                var images=new Frame[2];
                for(int i=0;i<=2;i++)
                {
                    if(i==order)
                    {
                        // Maintain an existing look across the first reveal.
                        // A new observer needs a complete earlier frame.
                        bool expected=tick==0 ? early:!covered;
                        if(Looks(p,time)!=expected)
                            throw new Exception($"observer order={order}, early={early}, cover={covered}, deferred={deferred}, tick={tick}");
                    }
                    if(i<2)images[i]=p.Render(i,time,covered:covered && i==1 && tick==0,confirm:!deferred).Image;
                }
                if(deferred)
                    for(int i=0;i<2;i++)p.Pets[i].ConfirmFriendly(images[i],p.Clock+time);
            }
        }
        Check(true,"a glance survives the reveal without flicker and cannot start on a missing sign");
    }

    private static void SeparateReveals()
    {
        // Equal signs are deliberate. Two unrelated fists cannot authorize
        // each other, even with all six surfaces drawn in a different order.
        var p=new Pair(count:6);
        for(int mask=0;mask<64;mask++)
        {
            FriendlyRound[] rounds=[new(0,4,false,false),new(2,5,false,false),new(3,1,false,false)];
            foreach(var r in rounds)
            {
                r.AnswerOffer(p.Pets[r.Guest],new Draw(0,0){Invite=.99,Answer=0});
                r.Advance(4.2,3.2);
            }
            for(int lane=5;lane>=0;lane--)
            {
                if((mask&(1<<lane))==0)continue;
                var r=rounds.Single(g=>g.Inviter==lane || g.Guest==lane);
                r.Confirm(lane,4.2,DeviceEmoji.Rock);
            }
            foreach(var r in rounds)
            {
                int pair=(1<<r.Inviter)|(1<<r.Guest);
                bool complete=(mask&pair)==pair;
                if(r.BothConfirmed(4.2)!=complete || r.BothConfirmed(4.21))
                    throw new Exception($"a mismatched pair was revealed for mask {mask}");
                r.Advance(4.3,3.3);
                if((r.Answer==FriendlyAnswer.Play)!=complete || r.BothConfirmed(4.3))
                    throw new Exception($"a hand from the previous tick was reused for mask {mask}");
            }
        }
        Check(true,"all 64 visibility combinations for three simultaneous pairs of equal signs");
    }

    private static void Seated()
    {
        var ordinary=new Pair();
        ordinary.AtCorner(.95);
        ordinary.Start();
        Check(ordinary.Space.CornerGreeting && ordinary.Space.RoundFor(ordinary.Pets[0])==null &&
            ordinary.Render(0,.6).Seated,"a long seated conversation remains possible");
        var tired=new Pair();
        tired.AtCorner(.04);
        tired.Pets[1].Life.Needs.Prime(.4,.89);
        tired.Start();
        var rest=tired.Render(1,1.36);
        Check(rest.Seated && tired.Round.Answer==FriendlyAnswer.Later && tired.Round.Result(0)==null,
            "sitting together does not imply a tired guest accepts");
        var p=new Pair();
        p.AtCorner(.04);
        var x=p.Pets.Select(a=>a.X).ToArray();
        p.Ready();
        var round=p.Round;
        for(int i=0;i<16;i++)
        {
            double time=3.15+i*.1;
            for(int lane=0;lane<2;lane++)
            {
                var art=p.Render(lane,time);
                if(!art.Seated || art.Image.Art!=7 || p.Pets[lane].X!=x[lane] ||
                   time<4.5 && !DeviceEmoji.IsHand(art.Image.Feeling))
                    throw new Exception("seated player lost a hand, the chair or its original location");
            }
        }
        p.Space.Evaluate(p.Pets[0],p.Clock+6.2);
        p.Space.Evaluate(p.Pets[1],p.Clock+7.5);
        bool released=!p.Space.Reacting && p.Pets.All(p=>p.Corner.Seated && p.Reaction==null);
        p.Space.Evaluate(p.Pets[1],p.Clock+27);
        Check(round.Result(0)==1 && released && p.Space.CornerGreetings==2 &&
            p.Space.CornerGreeting && p.Space.RoundFor(p.Pets[1])!=round,
            "a seated round keeps both chairs, a quiet interval and a fresh reunion");
    }

    private static void DreamOnlyWhileAsleep()
    {
        var pair=new Pair();
        var actor=pair.Pets[0];
        var body=pair.Ordinary[0];
        var dream=DreamBubble.Compose(body,body,0,true);
        var awake=DreamBubble.Compose(body,body,0,false,awake:true);
        static int Background(Frame image)
        {
            var pixel=new int[1];
            // Sample inside the rim and above the miniature at either size.
            image.Image.CopyPixels(new System.Windows.Int32Rect(image.Bubble.X,image.BubbleBounds.Y+4,1,1),pixel,4,0);
            return pixel[0]&0x00ffffff;
        }
        Check(Background(dream)==0x425594 && Background(awake)==0xffffff &&
            actor.Thought.Show(actor,dream,2,false)==body,
            "only the dream has a night sky, and waking discards stale dream artwork");
    }

    private static void BriefAttention()
    {
        static void Rest(Walker pet)
        {
            var frames=new GreetingFrames(new RestFrames(new Library()));
            frames.Rest.Store(frames.Rest.Seat,Sample.Make(frames.Rest.Seat,pet.Lane));
            if(!pet.Life.TryRestAtRefuge(pet,frames,true))throw new Exception("missing rest fixture");
        }
        foreach(int first in new[]{0,1})
        {
            var p=new Pair();
            var a=p.Pets[0];var b=p.Pets[1];
            Rest(a); Rest(b);
            p.Start(first);
            a.Life.End();
            p.Space.Evaluate(b,2.9);
            Check(!p.Space.Reacting && p.Space.Rolls==0 && p.Space.Encounters==1 && b.Life.Busy,
                "neither interrupts a busy friend, order "+first);
            b.Life.End();
            p.Space.Evaluate(p.Pets[1-first],3);
            p.Space.Evaluate(p.Pets[first],3);
            Check(p.Space.Reacting && p.Space.Rolls==1 && p.Space.Encounters==1 &&
                a.PeerCue.Id==0 && b.PeerCue.Id==0,
                "same pair gets one ordinary draw at two seconds, order "+first);
        }
        {
            var p=new Pair();
            var a=p.Pets[0];var b=p.Pets[1];
            Rest(a);
            p.Start();
            b.X=1800;
            p.Space.Evaluate(a,1.1);
            b.X=a.X+220;
            p.Space.Evaluate(a,2.6);
            a.Life.End();
            p.Space.Evaluate(b,3.2);
            Check(p.Space.Reacting && p.Space.Rolls==1 && p.Space.Encounters==2,
                "separation permits a fresh encounter even when only one walker updated");
            p.Space.EndGreeting(a,4);
            b.X=1800;
            p.Space.Evaluate(a,5);
            b.X=a.X+220;
            Rest(a);
            p.Space.Evaluate(b,33.5);
            a.Life.End();
            p.Space.Evaluate(a,34.1);
            Check(!p.Space.Reacting && p.Space.Rolls==1 && p.Space.Encounters==3,
                "a busy arrival during the thirty-second quiet interval stays quiet");
        }
        foreach(string lost in new[]{"expired","hidden","covered","distance","other","drag","approach","miss"})
        {
            var p=new Pair(count:lost=="other"?3:2);
            var a=p.Pets[0];var b=p.Pets[1];
            Rest(a);
            p.Start();
            double now=2;
            switch(lost)
            {
                case "expired":now=3.001;break;
                case "hidden":b.Occluded=true;p.Space.Evaluate(a,1.2);b.Occluded=false;break;
                case "covered":a.PartialCover=3;p.Space.Evaluate(b,1.2);a.PartialCover=0;break;
                case "distance":b.X=a.X+p.Space.NoticeDistance(a,b)+1;p.Space.Evaluate(a,1.2);b.X=a.X+220;break;
                case "other":
                    p.Pets[2].X=a.X-210;p.Space.Evaluate(a,1.2);p.Pets[2].X=2200;break;
                case "drag":
                    if(!p.Space.BeginDrag(b,b.X,1.2))throw new Exception("failed grip");
                    p.Space.Drop(b,b.X,1.4);break;
                case "approach":b.Aim(1400);p.Space.Evaluate(a,1.2);b.Aim(null);break;
                case "miss":p.Dice.FirstRoll=1;break;
            }
            a.Life.End();
            p.Space.Evaluate(b,now);
            p.Space.Evaluate(a,now+.1);
            p.Space.Evaluate(b,40);
            Check(!p.Space.Reacting && p.Space.Rolls==(lost=="miss"?1:0),
                "no repeated draw after "+lost);
        }
    }

    private static void Reunion()
    {
        var p=new Pair();
        p.Ready();
        var a=p.Pets[0];var b=p.Pets[1];var old=p.Round;
        var stale=p.Render(0,3.2).Image;
        p.Render(1,3.2);
        if(!p.Space.BeginDrag(b,b.X,4.21))throw new Exception("could not move the guest");
        p.Space.Move(b,1840);
        p.Space.Drop(b,1840,4.25);
        // StartGrip schedules its ordinary drag frames. The new chat must use the cache.
        int rolls=p.Space.Rolls,afterGrip=p.Requests;
        // A quick return is not a request to keep playing, even if the
        // partners remain together past the end of their quiet interval.
        b.X=a.X+220;
        p.Space.Evaluate(a,9);
        p.Space.Evaluate(b,36);
        Check(!p.Space.Reacting && p.Space.Rolls==rolls && old.Result(0)==null &&
            a.FriendlyMark==ThoughtFeeling.None && b.FriendlyMark==ThoughtFeeling.None &&
            a.Thought.HandFrame==null && b.Thought.HandFrame==null,"no replay after moving a guest back");
        b.X=1840;
        p.Space.Evaluate(a,37);
        b.X=a.X+220;
        p.Dice.NewMeeting();
        p.Dice.Play=.999;
        p.Clock=39;
        p.Start(1);
        a.ConfirmFriendly(stale,4.2);
        p.Render(1,1.15);p.Render(0,1.15);
        var reply=p.Render(p.Round.Inviter,2.4);
        Check(p.Space.Rolls==rolls+1 && old!=p.Round && old.Result(0)==null &&
            p.Round.Answer==FriendlyAnswer.Chat && !reply.Decorated && reply.Image.Expression==5 &&
            p.Round.Result(1)==null && p.Requests==afterGrip,"new encounter can become a chat without the previous signs or score");
    }

    internal static void Run()
    {
        DeviceEmoji.Clear();
        try
        {
            Check(DeviceEmoji.Symbol(DeviceEmoji.Rock)=="✊" && DeviceEmoji.Symbol(DeviceEmoji.Paper)=="✋" &&
                DeviceEmoji.Symbol(DeviceEmoji.Scissors)=="✌️" && Enum.GetValues<ThoughtFeeling>().Length==9,
                "hands are native glyphs outside the eight emotions");
            Choices();
            DeclineInTurns();
            Hands();
            ResumeBeforeReveal();
            WaitForHeadroom();
            RestingHands();
            SharedHandSpace();
            ChatVariety();
            CancelPausedGame();
            CoverBoundary();
            Interrupted();
            Reunion();
            BriefAttention();
            SeparateReveals();
            Watcher();
            WatchVisibility();
            Seated();
            DreamOnlyWhileAsleep();
            OptionalReplies();
            ColdStanding();
            ColdSeats();
        }
        finally {DeviceEmoji.Clear();}
    }
}
