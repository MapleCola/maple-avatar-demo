using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;

namespace Avatar;

internal sealed partial class WalkWindow
{
    private LayerGroup? layers;
    private BubbleOrder bubbleOrder;

    private sealed class LayerGroup:IPetOrder
    {
        private static readonly ConditionalWeakTable<MeetingSpace,LayerGroup> groups=new();
        private readonly List<WalkWindow> windows=new(MeetingSpace.MaxPets);
        private readonly PetOrder order=new();

        internal static LayerGroup Join(WalkWindow surface,MeetingSpace space)
        {
            var group=groups.GetOrCreateValue(space);
            var clock=surface.scene.Clock;
            if(!group.windows.Exists(w=>w.scene.Clock==clock))clock.Drawn+=group.Arrange;
            group.windows.Add(surface);
            group.order.Invalidate();
            return group;
        }

        internal void Remove(WalkWindow surface)
        {
            windows.Remove(surface);
            order.Forget(surface.hwnd);
            var clock=surface.scene.Clock;
            if(!windows.Exists(w=>w.scene.Clock==clock))clock.Drawn-=Arrange;
        }

        internal void VisibilityChanged(WalkWindow surface)
        {
            if(surface.IsVisible)order.Invalidate();
            else order.Forget(surface.hwnd);
        }

        internal void Raised()=>order.Invalidate();

        internal bool CoversNeighbour(WalkWindow owner,SpriteLayout drawing)
        {
            Span<BubbleOrder> peers=stackalloc BubbleOrder[MeetingSpace.MaxPets];
            Span<Rect> bodies=stackalloc Rect[MeetingSpace.MaxPets];
            bodies.Clear();
            bodies[owner.lane]=drawing.Ink;
            int count=0,seen=1<<owner.lane;
            for(int i=windows.Count-1;i>=0;i--)
            {
                var w=windows[i];
                if(w==owner || w.closed || !w.IsVisible || w.canvas.Opacity<=0 || w.covered ||
                   w.painted is not {} other || w.actor is not {} a || a.Space.At(a.Lane)!=a)continue;
                // A replacement can coexist with its closing predecessor.
                if((seen & (1<<a.Lane))!=0)continue;
                seen|=1<<a.Lane;
                if(drawing.CoversPeer(other.Ink,owner.path.Scale,owner.Current.Right))return true;
                bodies[a.Lane]=other.Ink;
                if(other.Decorated && (!w.bubbleOrder.Hand || a.Space.RoundFor(a)?.BothConfirmed(owner.last)==true))
                    peers[count++]=w.bubbleOrder;
            }
            return owner.bubbleOrder.YieldsTo(peers[..count],bodies);
        }

        private bool PartnerVisible(Walker? partner)
        {
            foreach(var w in windows)
                if(w.actor==partner && !w.closed && w.IsVisible && w.hwnd!=0)return true;
            return false;
        }

        // Evaluate after every surface has painted the same frame. One
        // partner can start or finish the encounter in the last callback.
        private void Arrange(double now)
        {
            Span<PetLayer> layers=stackalloc PetLayer[MeetingSpace.MaxPets];
            int count=0,visible=0;
            // A replacement can load before the old HWND has finished
            // closing. Give each lane only its newest visible surface.
            for(int i=windows.Count-1;i>=0;i--)
            {
                var w=windows[i];
                if(w.closed || !w.IsVisible || w.hwnd==0 || w.actor is not {} a ||
                    a.Space.At(a.Lane)!=a)continue;
                int bit=1<<a.Lane;
                if((visible&bit)!=0)continue;
                visible|=bit;
                bool reacting=a.Space.IsReacting(a) && PartnerVisible(a.Space.Other(a));
                var box=w.canvas.Opacity>0 && !w.covered && w.painted is {} drawing ? drawing.Box:Rect.Empty;
                layers[count++]=new(w.hwnd,box,reacting,a.Space.IsHeld(a));
            }
            order.Update(layers[..count],this,now);
        }

        public bool Read(Span<nint> handles)=>WindowsSource.ReadPetOrder(handles);

        public bool PlaceBehind(nint handle,nint anchor)
        {
            const uint keepSize=0x0001,keepPosition=0x0002,noActivate=0x0010,keepOwner=0x0200;
            return SetWindowPos(handle,anchor,0,0,0,0,keepSize|keepPosition|noActivate|keepOwner);
        }
    }
}
