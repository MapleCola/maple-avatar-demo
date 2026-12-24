using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Avatar;

[JsonConverter(typeof(IntensityJson))]
internal enum Intensity { Auto, Off, Low, Normal, High, Brisk }

// A malformed field must not erase the other settings in an existing profile.
internal sealed class IntensityJson : JsonConverter<Intensity>
{
    public override Intensity Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType==JsonTokenType.Number && reader.TryGetInt32(out int n))
            return Activity.Valid((Intensity)n);
        reader.Skip();
        return Intensity.Auto;
    }
    public override void Write(Utf8JsonWriter writer,Intensity value,JsonSerializerOptions options) =>
        writer.WriteNumberValue((int)Activity.Valid(value));
}

internal static class Activity
{
    public static readonly string[] Labels = ["0 끔","1","2","3","4","5 활발"];
    public static Intensity Valid(Intensity value) => Enum.IsDefined(value) ? value : Intensity.Auto;
    // Numeric storage predates the 0–5 scale. Keep the existing wire values.
    private static readonly Intensity[] Levels =
        [Intensity.Off,Intensity.Low,Intensity.Normal,Intensity.Auto,Intensity.Brisk,Intensity.High];
    public static int Index(Intensity value) => Array.IndexOf(Levels,Valid(value));
    public static Intensity At(int index) => (uint)index<Levels.Length ? Levels[index] : Intensity.Auto;

    // Movement rate and the four-frame cadence are deliberately independent.
    public static double Rest(Intensity value,double natural) => value switch
    {
        Intensity.Low => 5.6,
        Intensity.Normal => 2.0,
        Intensity.Brisk => .57,
        Intensity.High => .28,
        _ => natural
    };
    public static double Bout(Intensity value) => value switch
    {
        Intensity.Low => 2.6,
        Intensity.Normal => 6.0,
        _ => double.PositiveInfinity
    };
    public static double Interval(Intensity value) => value switch
    {
        Intensity.Low => 4.8,
        Intensity.Normal => 1.6,
        Intensity.Brisk => .65,
        Intensity.High => .38,
        _ => 1
    };

    public static WalkPolicy.Step? FromHere(Walker actor,Ground from,OpenEdge edge,nint last,nint older)
    {
        double x=actor.X, scale=edge.Path.TravelScale;
        var to=edge.Part;
        double rise=from.Y-to.Y;
        if (from.Id==to.Id || !from.Supports(x) || rise<=15*scale) return null;
        bool high=rise>100*scale;
        if(high && !actor.Options.HighJump) return null;
        double land=to.Clamp(x);
        double limit=high ? Math.Min(520*scale,.72*edge.Area.Work.Height) : 0;
        if(JumpArc.Plan(x,from.Y,land,to.Y,scale,edge.Ceiling,limit)==null) return null;
        double score=WalkPolicy.Cost(x,actor.FacingRight,x,land,to,scale,high,last,older);
        return new(x,land,limit,score+Math.Abs(land-x)/scale*.06);
    }

    public static WalkPolicy.Skip? InPlace(Ground floor,double x,double scale,double minFoot,int energy)
    {
        double height=(22+5*energy)*scale;
        if(floor.Id!=0 || !floor.Supports(x) || floor.Y-height<minFoot || scale<=0) return null;
        return new(x,height,.72*Math.Sqrt(height/(65*scale)));
    }
}
