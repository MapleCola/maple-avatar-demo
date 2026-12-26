using System;
using System.Windows;

namespace Avatar;

// All geometry is physical pixels. The walking corridor never depends on the temporary pose.
internal readonly record struct SpriteLayout(Rect Box, Rect Ink, Frame Image, double ContactY,
    bool Seated, bool OverBottom)
{
    // A clipped host may no longer be symmetric around the original sprite pivot.
    public double Center { get; init; } = Box.Left + Box.Width / 2;
    public bool Decorated => Image!=null && Image!=Image.Body;

    // Check the rendered bubble only. Crossing paths and click targets
    // stay unchanged. Hand signs have their own synchronized reveal.
    internal bool CoversPeer(Rect ink,double scale,bool right) =>
        Decorated && !DeviceEmoji.IsHand(Image.Feeling) && Box.IntersectsWith(ink) &&
        PeerOverlap(DecorationPixels(scale,right),ink,Image.DreamArt>=0);

    // A bubble above or beside a chair never participates in hit testing.
    public bool OverDecoration(Point pointer) =>
        Decorated && !Ink.Contains(pointer) && Box.Contains(pointer);

    // This affects only painting. A hidden body continues its walk.
    public Occlusion PaintMask(Occlusion mask,bool covered) =>
        covered && Decorated ? mask with { Full=true } : mask;

    public Point Origin(Rect host, double scale, double device) =>
        new((Center - host.Left - 150 * scale) / device, (ContactY - host.Top - 200 * scale) / device);

    internal static Rect Pixels(Int32Rect bounds,double center,double contact,double scale,bool right)
    {
        double dx=right ? 150-bounds.X-bounds.Width : bounds.X-150;
        return new(center+dx*scale,contact+(bounds.Y-200)*scale,bounds.Width*scale,bounds.Height*scale);
    }

    // Dreams are projected onto a binary grid. Compare a peer's edge on
    // that same grid so that a mathematical tangent at e.g. 1.6x is clear.
    // Host masks, click targets and walk geometry keep their exact edges.
    internal static bool PeerOverlap(Rect a,Rect b,bool dream)
    {
        var r=Rect.Intersect(a,b);
        return r is {Width:>0,Height:>0} && (!dream ||
            Snap(r.Left)<Snap(r.Right) && Snap(r.Top)<Snap(r.Bottom));
    }

    private static double Snap(double value)
    {
        // Subtracting the origin and adding it back recovers the far edge.
        const double grid=1<<28;
        return Math.Round(value*grid)/grid;
    }

    // Project both edges from the same pivot. Adding a scaled width to a
    // negative X can otherwise leak a fraction past zero and become a whole
    // pixel when the host rounds outwards (notably at 80% on a left display).
    private static Rect DreamPixels(Int32Rect b,double center,double contact,double scale,bool right)
    {
        int dx=right ? 150-b.X-b.Width:b.X-150;
        double x=Snap(center+dx*scale),y=Snap(contact+(b.Y-200)*scale);
        return new(x,y,Snap(center+(dx+b.Width)*scale)-x,
            Snap(contact+(b.Y+b.Height-200)*scale)-y);
    }

    internal Rect DecorationPixels(double scale,bool right) => Image.DreamArt>=0 ?
        DreamPixels(Image.BubbleBounds,Center,ContactY,scale,right) :
        Pixels(Image.BubbleBounds,Center,ContactY,scale,right);

    // On a large display one source dot spans several screen pixels. Use
    // the same target for both postures, adding one dot at a time until
    // their projected diameters match. Never stretch a face or move a pet.
    private static double RoomDiameter(double unit,bool sample)
    {
        const double seated=IndoorPortrait.SeatScale, prone=IndoorPortrait.ProneScale;
        const double step=(seated+prone)/2;
        double size=39.5;
        if(!sample)
            while(size+step<=44.5 &&
                  Math.Abs(Math.Round(size/seated)*seated-Math.Round(size/prone)*prone)*unit>2)
                size+=step;
        return size;
    }

    // Every seat has a free side towards its nearest wall. Reserve the
    // other side for its neighbour even if that neighbour has not arrived.
    internal static BubbleSite? Beside(Rect room,int seat,Frame body,double center,
        double contact,double scale,bool right,bool dream=false)
    {
        if(room.IsEmpty || (uint)seat>=HomeRoom.Seats || !(scale>0))return null;
        double unit=HomeRoom.Unit(room);
        var anchor=HomeRoom.Seat(room,seat);
        if(Math.Abs(center-anchor.X)>Math.Max(unit,1))return null;
        int side=((seat&1)==0 ? -1:1)*(right ? -1:1);
        var b=body.Bounds;
        // Ordinary exchanges stay inside the post. A sleeper may use
        // the spare margin up to two units inside the artwork.
        double inset=(dream ? 2:15)*unit;
        var bay=new Rect(room.Left+inset,anchor.Y-(HomeRoom.Above-2)*unit,
            room.Width-2*inset,(HomeRoom.Above-2)*unit);
        // A broad hat on the upper left seat can leave only 36 source
        // pixels between the sleeper and the post. Grow the dream into
        // the spare space in its own bay, never shrink or move the body.
        int target=(int)Math.Round((dream ? 62:RoomDiameter(unit,body.IsSample))*unit/scale);
        if(target is <16 or >300)return null;
        int gap=Math.Max(1,(int)Math.Floor(1.5*unit/scale));
        int top=(int)Math.Ceiling(200+(bay.Top-contact)/scale);
        int bottom=(int)Math.Floor(200+(bay.Bottom-contact)/scale);
        for(int d=target;d>=(dream ? 21:target);d--)
        {
            int left=side<0 ? b.X-gap-d:b.X+b.Width+gap;
            if(left<0 || left+d>300)continue;
            int min=Math.Max(b.Y,Math.Max(0,top)+d/2);
            int max=Math.Min(b.Y+b.Height-1,Math.Min(300,bottom)-d+d/2);
            if(max<min)continue;
            // A long ribbon can hang from the floor above. Leave room
            // below that floor while keeping the tail next to this face.
            int drop=dream && seat<4 ? Math.Min(6,d/8):0;
            int y=Math.Clamp(b.Y+Math.Max(d/2,2*b.Height/5)+drop,min,max);
            var site=new BubbleSite(left+d/2,y,side,d);
            var pixels=Pixels(site.Bounds,center,contact,scale,right);
            if(bay.Contains(pixels))return site;
            // A tall outfit can put the disc exactly on a fractional
            // floor line. Round into the bay before giving up that size.
            if(pixels.Bottom>bay.Bottom && y>min)site=site with {Y=y-1};
            else if(pixels.Top<bay.Top && y<max)site=site with {Y=y+1};
            else continue;
            if(bay.Contains(Pixels(site.Bounds,center,contact,scale,right)))return site;
        }
        return null;
    }

    private static Rect Envelope(Rect pixels)
    {
        double x=Math.Floor(pixels.Left),y=Math.Floor(pixels.Top);
        return new(x,y,Math.Ceiling(pixels.Right)-x,Math.Ceiling(pixels.Bottom)-y);
    }

    // Choose from this monitor's working area only. A change in protection
    // or foreground window must hide a dream, never push it to another side.
    internal static BubbleSite? DreamSite(Rect work,Frame body,double center,
        double contact,double scale,bool right)
    {
        if(work.IsEmpty || !(scale>0))return null;
        bool Fits(BubbleSite site)
        {
            var r=site.Bounds;
            return r.X>=0 && r.Y>=0 && r.X+r.Width<=300 && r.Y+r.Height<=300 &&
                work.Contains(Envelope(DreamPixels(r,center,contact,scale,right)));
        }
        var above=BubbleSite.Above(body,true);
        if(Fits(above))return above;

        var b=body.Bounds;
        var small=new BubbleSite(149,b.Y-36,0,42);
        if(small!=above && Fits(small))return small;

        // A sleeper on a high ledge can still have space beside its head.
        // Positive and negative sides refer to the unreflected sheet.
        int top=Math.Max(0,(int)Math.Ceiling(200+(Math.Ceiling(work.Top)-contact)/scale));
        int bottom=Math.Min(300,(int)Math.Floor(200+(Math.Floor(work.Bottom)-contact)/scale));
        ReadOnlySpan<int> sizes=[64,48,42];
        foreach(int d in sizes)
        {
            if(bottom-top<d)continue;
            int y=Math.Clamp(b.Y+Math.Min(8,b.Height/3),top+d/2,bottom-d/2);
            for(int side=-1;side<=1;side+=2)
            {
                int x=side<0 ? b.X-2-d/2:b.X+b.Width+2+d/2;
                var site=new BubbleSite(x,y,side,d);
                if(Fits(site))return site;
            }
        }
        return null;
    }

    public static SpriteLayout Plan(DesktopArea area, WalkResult result, Frame ordinary, Frame? extra,
        bool useBottomReserve = true,Walker? actor=null,double now=0,ScreenBlock block=default,
        Rect? foreground=null)
    {
        var path = result.Path;
        double scale = path.Scale;
        double width = path.Width, anchor = path.AnchorY, below = path.Height - anchor;
        double left = MotionV4.Pixel(result.Action.Center - width / 2);
        double center = left + width / 2;
        double top = MotionV4.Pixel(result.RenderY(area.Work.Top, false));
        double contact = top + anchor;
        bool seated = result.Sitting && extra?.Body.Walkable == true;
        bool bottom = result.Foot.Ground.Id == 0 && Math.Abs(result.Foot.Y - area.Work.Bottom) < .5;
        // An accessory below the foot anchor is also present in ordinary walk frames.
        // Retain that envelope, bounded by the monitor. Only sitting may claim extra room.
        // Keep the ordinary silhouette while taking off and landing next to a Dock.
        double reserve = bottom || result.Foot.Flying || result.Foot.Mode == TravelMode.Climb
            ? area.BottomSpace : 0;
        double allowedBelow = seated && useBottomReserve ? reserve : Math.Min(reserve, below);
        if (extra != null)
        {
            var b = extra.Body.Bounds;
            double radius = Math.Ceiling(Math.Max(150 - b.X, b.X + b.Width - 150) * scale);
            double above = Math.Ceiling((200 - b.Y) * scale);
            double under = Math.Ceiling((b.Y + b.Height - 200) * scale);
            if (seated && (!bottom || useBottomReserve))
            {
                double room = Math.Floor(area.Work.Bottom + allowedBelow - contact - Math.Max(0, under));
                double shift = Math.Min(MotionV4.Pixel(result.Offset), Math.Max(0, room));
                contact += shift;
            }
            // A resting sprawl is not a chair pose. It may be wider than
            // the standing stride, but its foot pin must stay on the floor.
            if (seated || result.Action.Gesture || extra.Body.Art==4 && actor?.GroupSeated==true ||
                result.Foot.Mode is TravelMode.Held or TravelMode.Climb || result.Foot.Flying)
            {
                // Grow around the original pivot. The walking path never changes with a pose.
                double pad = Math.Ceiling(Math.Max(0, radius - width / 2));
                left -= pad;
                width += 2 * pad;
                anchor = Math.Max(above, anchor);
                below = Math.Max(below, under);
                top = contact - anchor;
            }
            else if (radius > width / 2 || above > anchor || under > below) extra = null;
        }
        var chosen = extra ?? ordinary;
        var body=chosen.Body;
        bool right=result.Action.Pose.Right;
        var ink=Pixels(body.Bounds,center,contact,scale,right);
        var box = new Rect(left, top, width, anchor + below);
        var visible = new Rect(area.Work.Left, area.Work.Top, area.Work.Width, area.Work.Height + allowedBelow);
        if(result.DisplayClip is {} strip && (box.Left<visible.Left || box.Right>visible.Right))
            visible=strip;
        if (result.Foot.Mode != TravelMode.Held)
        {
            // Clip the actual window and hit region together. A pose reaching past one
            // edge must neither spill onto the next display nor lose its visible face.
            if (!visible.Contains(box))
            {
                box = Rect.Intersect(box, visible);
                ink = Rect.Intersect(ink, box);
                if (ink.Width <= 0 || ink.Height <= 0)
                {
                    if (extra != null) return Plan(area, result, ordinary, null, useBottomReserve,actor,now,block,foreground);
                    // A disconnected display can leave the falling body above the next screen.
                    // Do not pass infinity from Rect.Empty on to the native hosts.
                    box = ink = new Rect(visible.Left, visible.Top, 0, 0);
                }
            }
        }
        var layout=new SpriteLayout(box, ink, body, contact, seated,
            seated && useBottomReserve && reserve > 0 && ink.Bottom > area.Work.Bottom) { Center = center };
        // Settle the pose before asking for any optional art. Never change
        // the pivot, seated offset, clipped body or climbing-guide geometry.
        if (ink.Width<=0 || ink.Height<=0 || result.DisplayClip.HasValue)
        {
            if(actor!=null)
            {
                actor.Thought.WithdrawReply(actor);
                if(actor.WatchOutfits)actor.NoteOutfit(null,now);
            }
            return layout;
        }
        if(result.Foot.Mode==TravelMode.Held && actor!=null)actor.Space.CheckHeldInk(actor,now,ink);
        // A visible body below a foreground window may lack headroom for a bubble.
        bool Hidden(Rect bubble) =>
            !visible.Contains(bubble) || block.BlocksTravel(bubble) ||
            foreground is {} front && Rect.Intersect(front,bubble) is {Width:>0,Height:>0} ||
            actor?.Space.Plan.Target is {Target:not 0} target &&
            Rect.Intersect(target.Frame,bubble) is {Width:>0,Height:>0};
        bool stable=result.Foot.Mode==TravelMode.Walking &&
            !result.AirFrame && result.Climbing==null && !result.OnPopup;
        // The current motion can be remembered even when the feet are
        // moving between supports and no bubble may be displayed yet.
        if (actor!=null)
        {
            if(actor.Reaction!=null && body.Expression>0 && extra==body &&
                result.Foot.Mode==TravelMode.Walking && !result.AirFrame && !result.OnPopup &&
                !Hidden(ink))actor.ConfirmGreetingFace(body,now);
            // An initially obstructed invitation can become a chat. Once
            // accepted, keep checking the private hand positions until reveal.
            if (actor.Reaction!=null && actor.Space.RoundFor(actor) is {} offer &&
                (offer.BeforeReveal || offer is {Answer:FriendlyAnswer.Waiting,HandSpaceBlocked:false}))
            {
                var resting=actor.RevealPose(seated) ?? (seated ? body:ordinary.Body);
                double baseline=seated ? contact :
                    MotionV4.Pixel(Math.Max(area.Work.Top,result.Foot.Y-path.AnchorY))+path.AnchorY;
                var hand=Pixels(BubbleSite.Above(resting,false).Bounds,center,baseline,scale,right);
                offer.ObserveHeadroom(actor.Lane,now,hand,!DreamBubble.Fits(resting) || Hidden(hand));
            }
            bool sleeping=chosen.DreamArt>=0 ||
                (actor.RestSleeping || actor.Life.Current==BreakPose.Nap) && SleepFaces.IsSleeping(body);
            BubbleSite? seat=null;
            if(actor.InHome && actor.GroupSeated)
                seat=Beside(HomeRoom.Bounds(actor.Space.Plan,area),actor.IndoorSeat,body,
                    center,contact,scale,right,sleeping);
            else if(!actor.InHome && sleeping)
                seat=DreamSite(area.Work,body,center,contact,scale,right);
            // Avoid starting a short clip when its first frame would
            // immediately be discarded by the host.
            bool allowDream=!sleeping;
            if(sleeping && stable && seat is {} site && !Hidden(ink))
            {
                var preview=DreamPixels(site.Bounds,center,contact,scale,right);
                allowDream=area.Work.Contains(Envelope(preview)) && !Hidden(preview);
            }
            if(actor.WatchOutfits)
                actor.NoteOutfit(!sleeping && stable && body.Walkable && !Hidden(ink) ? body:null,now);
            if(!sleeping && actor.CanRememberPose(body,now) && !Hidden(ink))
                actor.RememberPose(body,now);
            chosen=actor.Thought.Show(actor,chosen,now,right,seat,allowDream);
            if(actor.Thought.ShowingReply && (!stable || Hidden(ink)))
            {
                actor.Thought.WithdrawReply(actor);
                return layout;
            }
        }
        if(!stable)return layout;
        if (chosen==body || chosen.Body!=body) return layout;
        var decorated=layout with {Image=chosen};
        var bubble=decorated.DecorationPixels(scale,right);
        var envelope=Envelope(bubble);
        if (Hidden(bubble) || chosen.DreamArt>=0 && !area.Work.Contains(envelope))
        {
            if(actor!=null)actor.Thought.WithdrawReply(actor);
            return layout;
        }
        if(DeviceEmoji.IsHand(chosen.Feeling) && actor?.Space.Dragging==true)
            actor.Space.RoundFor(actor)?.CheckDragInk(actor.Lane,now,bubble);
        // Round outwards in physical coordinates. Rounding the anchor or
        // re-centring an asymmetric bubble would move the feet on a flip.
        box.Union(envelope);
        return decorated with {Box=Rect.Intersect(box,visible)};
    }
}

// Keep the first visible scene while a second dream enters the same space.
// Animation cells change continuously, so neither picture identity nor
// window-update order can decide which thought stays visible.
internal readonly record struct BubbleOrder(Rect Bounds,double Since,int Lane,bool Dream,bool Hand,bool Speech=false)
{
    internal BubbleOrder Next(SpriteLayout drawing,double scale,bool right,int lane,double now,
        bool wasVisible)
    {
        if(!drawing.Decorated)return default;
        bool dream=drawing.Image.DreamArt>=0,hand=DeviceEmoji.IsHand(drawing.Image.Feeling);
        bool same=wasVisible && Bounds.Width>0 && Dream==dream && Hand==hand && Speech==drawing.Image.Speech && Since<=now;
        return new(drawing.DecorationPixels(scale,right),same ? Since:now,lane,dream,hand,drawing.Image.Speech);
    }

    private bool Before(BubbleOrder other)
    {
        if(Hand!=other.Hand)return Hand;
        if(Since!=other.Since)return Since<other.Since;
        return Dream!=other.Dream ? !Dream:Lane<other.Lane;
    }

    private bool Conflicts(BubbleOrder other) => (Dream || other.Dream || Speech || other.Speech) &&
        SpriteLayout.PeerOverlap(Bounds,other.Bounds,Dream || other.Dream);

    private bool CoversBody(ReadOnlySpan<Rect> bodies)
    {
        for(int i=0;i<bodies.Length;i++)
            if(i!=Lane && SpriteLayout.PeerOverlap(Bounds,bodies[i],Dream))return true;
        return false;
    }

    // A overlaps B, B overlaps C, and A and C can both stay. Do not let
    // a rejected B veto C just because the host visited its lane first.
    // Only sort on a real conflict. The callers supply at most five peers.
    internal bool YieldsTo(Span<BubbleOrder> peers,ReadOnlySpan<Rect> bodies)
    {
        if(Hand)return false;
        int first=0;
        while(first<peers.Length && !(Conflicts(peers[first]) && peers[first].Before(this)))first++;
        if(first==peers.Length)return false;
        int count=0;
        foreach(var candidate in peers)
        {
            if(!candidate.Before(this) || !candidate.Hand && candidate.CoversBody(bodies))continue;
            int pos=count++;
            while(pos>0 && candidate.Before(peers[pos-1]))
            {
                peers[pos]=peers[pos-1];
                pos--;
            }
            peers[pos]=candidate;
        }
        int kept=0;
        foreach(var candidate in peers[..count])
        {
            int i=0;
            while(i<kept && !candidate.Conflicts(peers[i]))i++;
            if(i<kept)continue;
            if(Conflicts(candidate))return true;
            peers[kept++]=candidate;
        }
        return false;
    }
}

internal readonly record struct Occlusion(bool Full, Rect Cut)
{
    public bool BodyHit => Full || !Cut.IsEmpty;
    public static Occlusion For(ScreenBlock block, Rect ink)
    {
        if (ink.Width <= 0 || ink.Height <= 0) return new(true,Rect.Empty);
        if (!block.Present) return new(false,Rect.Empty);
        // Unknown popup geometry is deliberately fail-closed until the next sample.
        if (block.Bounds is not { } box) return new(true,Rect.Empty);
        var cut = Rect.Intersect(box, ink);
        if (cut.Width <= 0 || cut.Height <= 0) cut = Rect.Empty;
        return new(box.Contains(ink), cut);
    }
}

// Raise our own nonactivating, click-through HWND at most once per continuous idle period.
// Do not chase the shell's Z order after it reclaims the foreground.
internal sealed class SeatOrder
{
    private bool used;
    public bool Enter(bool idle, bool overlaps, bool blocked, bool moving)
    {
        if (!idle) used = false;
        if (!idle || used || !overlaps || blocked || moving) return false;
        used = true;
        return true;
    }
}
