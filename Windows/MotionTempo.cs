using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Avatar;

// The walking reference is shared, the response to interest and exertion belongs
// to one walker. No extra timers, random draws or art requests for this clock.
internal sealed class MotionTempo(MeetingSpace space)
{
    public const int Default=8;
    public static bool Valid(int fps)=>fps is 4 or 6 or 8 or 10 or 12;
    public static readonly string[] Titles=["매우 느리게","느리게","보통","빠르게","매우 빠르게"];
    private double bias, familiar=.5, novelty;
    public void Reset(){bias=novelty=0;familiar=.5;}
    // Repeated window changes cannot stack boosts.
    public void Notice()=>novelty=.68;
    public double Fps=>space.MotionFps*(1+bias);
    public double Scale=>Fps/Default;
    public static double BlinkRate(double scale)=>Math.Clamp(10*scale,6,15);

    public void Update(double dt,double curiosity,double fatigue)
    {
        // Interest is often saturated during a quiet patrol. Respond mainly to
        // a rise above this walker's recent level and to a nearby window change.
        // Sustained interest settles down, sustained fatigue still slows the feet.
        familiar+=(curiosity-familiar)*(dt/(7+dt));
        novelty*=3/(3+dt);
        double rise=Math.Clamp(2.9*(curiosity-familiar),-.25,1.15);
        double drive=(rise+novelty)*(1-.65*fatigue)+.1*(curiosity-.6)-1.65*(fatigue-.15);
        double goal=.25*Math.Clamp(drive,-1,1);
        bias+=(goal-bias)*(dt/(.68+dt));
    }
}

// Read an old profile or an invalid preset without losing the other preferences.
internal sealed class TempoJson : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
    {
        if(reader.TokenType==JsonTokenType.Number && reader.TryGetInt32(out int n) && MotionTempo.Valid(n)) return n;
        reader.Skip();
        return MotionTempo.Default;
    }
    public override void Write(Utf8JsonWriter writer,int value,JsonSerializerOptions options)=>writer.WriteNumberValue(value);
}
