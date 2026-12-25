namespace Avatar;

internal static class PullHistoryChecks
{
    private sealed class Desk : IEnvironmentSource
    {
        public uint? Owner=11;
        public int Reads;
        public Reading Read()=>default;
        public uint? WindowOwner(nint window) {Reads++;return Owner;}
    }

    private static void Check(bool ok,string message)=>Checks.Check(ok,"window pull memory "+message);

    public static void Run()
    {
        var desk=new Desk();
        var scene=new Scene(desk);
        var s=new MeetingSpace();
        void Pull(int id,double at)=>s.PulledDown(id,at,scene,desk.Owner);
        bool Avoid(int id,double at)
        {
            s.Expire(at,scene);
            return s.Avoids(id);
        }

        // Each release is less than ten minutes after the previous one,
        // but the third and fourth occur long after the first ten minutes.
        Pull(1,0);
        Check(Avoid(1,59.999) && !Avoid(1,60),"first release unlocks at one minute");
        Pull(1,540);
        Check(Avoid(1,719.999) && !Avoid(1,720),"second release unlocks at three minutes");
        Pull(1,1080);
        Check(Avoid(1,1379.999) && !Avoid(1,1380),"third release still counts after the initial ten minutes");
        Pull(1,1620);
        Pull(2,1700);
        Check(Avoid(2,1759.999) && !Avoid(2,1760) && Avoid(1,1760),
            "a later first pull unlocks before an earlier fourth pull in the same app");
        Check(Avoid(1,2219.999),"fourth release blocks the whole tenth minute");
        Pull(1,2219.999);
        Check(Avoid(1,2819.998) && !Avoid(1,2819.999),
            "another pull at the cap renews both clocks without stacking");
        int completed=desk.Reads;
        s.Expire(2820,scene);
        Check(desk.Reads==completed,"no owner polling after the final tracking deadline");
        Pull(1,2820);
        Check(Avoid(1,2879.999) && !Avoid(1,2880),"first minute returns after a ten-minute pause");

        // The engine may be suspended, with no frame at the deadline.
        Pull(3,3000);
        Pull(3,3600);
        Check(!Avoid(3,3660),"exactly ten minutes between releases resets without an intervening tick");
        Pull(4,3700);
        Pull(4,4299.999);
        Check(Avoid(4,4359.999) && !Avoid(4,4479.999),"a pull just before expiry renews without an intervening tick");

        Pull(5,4600);
        Check(!Avoid(5,4660),"unlocked during the memory interval");
        desk.Owner=0;
        s.Expire(4661,scene);
        desk.Owner=11;
        Pull(5,4662);
        Check(!Avoid(5,4722),"close and reopen clears the dormant count even for the same app");
        Pull(6,4800);
        desk.Owner=15;
        Pull(6,4890);
        Check(!Avoid(6,4950),"a replacement owner never inherits the count between polls");
        Pull(7,5000);
        desk.Owner=null;
        s.Expire(5070,scene);
        Pull(7,5090);
        Check(Avoid(7,5150),"an unobserved owner does not erase a real second pull");
        desk.Owner=15;
        s.PulledDown(7,5180,scene,99);
        Check(!Avoid(7,5270),"a mismatched grip cannot extend the current owner's pause");
        Pull(8,5300);
        desk.Owner=16;
        s.Expire(5400,scene);
        desk.Owner=15;
        Pull(8,5401);
        Check(!Avoid(8,5461),"a different owner during the unlocked interval clears old history");

        // Independent reference model, including periods with no calls to Expire.
        var rng=new Random(723);
        var model=new Dictionary<int,(double Last,int Level)>();
        int[] spans=[60,180,300,600];
        double now=6000;
        int observed=0;
        for(int i=0;i<5000;i++)
        {
            now+=i%97==0 ? 600 : rng.Next(0,41);
            int id=rng.Next(1,15);
            int level=model.TryGetValue(id,out var before) && now-before.Last<600
                ? Math.Min(3,before.Level+1) : 0;
            Pull(id,now);
            model[id]=(now,level);
            if(i%3==0)s.Expire(now,scene);
            foreach(var pair in model)
            {
                var (last,n)=pair.Value;
                if(s.Avoids(pair.Key)!=(now-last<spans[n]))
                    throw new Exception($"window {pair.Key} at {now} last={last} level={n}");
                observed++;
            }
        }
        Check(observed>68000,"interleaved window histories match an independent rolling deadline model");
    }
}
