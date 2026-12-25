using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Model HWND_TOPMOST pets only. A placement using the global top,
    // an absent HWND, or a different application's handle fails the test.
    private sealed class TestPetStack(params nint[] handles):IPetOrder
    {
        internal readonly List<nint> Front=new(handles);
        internal int Reads,Moves;
        internal bool Fail;
        public bool Read(Span<nint> visible)
        {
            Reads++;
            if(Fail)return false;
            int at=0;
            foreach(var h in Front)
                if(visible[at..].Contains(h))
                {
                    int j=visible[at..].IndexOf(h)+at;
                    (visible[at],visible[j])=(visible[j],visible[at]);
                    at++;
                }
            return at==visible.Length;
        }
        public bool PlaceBehind(nint handle,nint anchor)
        {
            if(handle<=0 || anchor<=0 || handle==anchor || !Front.Contains(anchor) ||
                !Front.Remove(handle))throw new Exception("invalid pet-only placement");
            Front.Insert(Front.IndexOf(anchor)+1,handle);
            Moves++;
            return true;
        }
    }

    private static void CheckPetOrder()
    {
        var baseOrder=new nint[]{3,1,5,2,4,6};
        var stack=new TestPetStack(baseOrder);
        var order=new PetOrder();
        var participants=new Rect(400,320,118,82);
        var bubble=new Rect(365,260,170,142);
        var onlyAbove=new Rect(378,250,72,54);
        var layers=Enumerable.Range(1,6).Select(i=>new PetLayer(i,i<=2 ? participants:onlyAbove,i<=2,false)).ToArray();
        double time=0;
        void Tick()=>order.Update(layers,stack,time+=.025);
        for(int i=0;i<40;i++)Tick();
        Check(stack.Reads==0 && stack.Moves==0,"separate pairs do not touch the window stack");
        layers[0]=layers[0] with {Box=bubble};
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{1,2,3,5,4,6}),
            "a passer touching only one bubble moves behind both participants");
        int moves=stack.Moves;
        for(int i=0;i<500;i++)
        {
            layers[2]=layers[2] with {Box=new(375+i%33,248+i%4,74,60)};
            Tick();
        }
        Check(stack.Reads==1 && stack.Moves==moves,
            "animation and changing bubble positions do not reorder the same group repeatedly");
        layers[3]=layers[3] with {Reacting=true};
        layers[5]=layers[5] with {Reacting=true};
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{1,2,4,6,3,5}),"two simultaneous pairs retain their original tie order");
        layers[4]=layers[4] with {Held=true};
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{5,1,2,4,6,3}),"the captured walker is always above both pairs");
        for(int i=0;i<6;i++)layers[i]=layers[i] with {Reacting=true,Held=false};
        Tick();
        Check(stack.Front.SequenceEqual(baseOrder),"three pairs never outrank one another");
        for(int i=0;i<6;i++)layers[i]=layers[i] with {Reacting=i<2};
        Tick();
        order.Forget(2);
        stack.Front.Remove(2);
        layers=layers.Where(p=>p.Handle!=2).Select(p=>p with {Reacting=false}).ToArray();
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{3,1,5,4,6}),"hiding a partner restores the surviving walkers");
        stack.Front.Insert(0,9);
        layers=[..layers,new PetLayer(9,participants,true,false)];
        layers[0]=layers[0] with {Reacting=true};
        order.Invalidate();
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{9,1,3,5,4,6}),"a replacement enters with its actual HWND order");
        order.Forget(3);
        stack.Front.Remove(3);
        stack.Front.Insert(0,8);
        layers[1]=layers[1] with {Handle=8};
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{9,1,8,5,4,6}),"replacing a passer cannot inherit an old participant role");
        foreach(int i in new[]{0,5})layers[i]=layers[i] with {Reacting=false};
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{8,9,1,5,4,6}),"ending the meeting restores the new natural order");
        layers[2]=layers[2] with {Held=true};
        stack.Fail=true;
        int reads=stack.Reads;
        for(int i=0;i<4;i++)Tick();
        Check(stack.Reads==reads+1 && stack.Front[0]==8,"an unavailable stack never promotes an unrelated HWND");
        stack.Fail=false;
        time+=.25;
        Tick();
        Check(stack.Front[0]==4,"a later stable snapshot recovers a held pet");
        layers[2]=layers[2] with {Held=false};
        Tick();
        Check(stack.Front.SequenceEqual(new nint[]{8,9,1,5,4,6}),"release restores the prior order");
    }
}
