using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Data;

namespace PokeFight.Core.Combat.Skills;

// Absolute world coordinates in millimetres. TargetingDef dimensions are in metres.
public readonly record struct AimPoint(int X, int Z);

public readonly struct CastWheel
{
    public TargetingDef Shape { get; }
    public Position Origin { get; }
    public AimPoint Center { get; }
    public double X { get; }
    public double Z { get; }
    public double Range => Shape.Range * 1000;

    public CastWheel(TargetingDef shape, Position origin, AimPoint aim)
    {
        Shape = shape;
        Origin = origin;
        double x = (double)aim.X - origin.X, z = (double)aim.Z - origin.Z;
        double length = Math.Sqrt(x * x + z * z);
        X = length == 0 ? 1 : x / length;
        Z = length == 0 ? 0 : z / length;
        Center = shape.Mode == "ground_circle" ? Along(Math.Min(length, Range)) : new(origin.X, origin.Z);
    }

    public AimPoint Along(double distance) => new(Origin.X + (int)Math.Round(distance * X),
        Origin.Z + (int)Math.Round(distance * Z));

    public double Forward(Position p) => (p.X - Origin.X) * X + (p.Z - Origin.Z) * Z;
    internal static double Distance(Position a, Position b)
    {
        double x = a.X - b.X, z = a.Z - b.Z;
        return Math.Sqrt(x * x + z * z);
    }

    // Radius already includes the generated accuracy tier. Apply stat stages exactly once.
    public bool Contains(Position p, double aimScale = 1, int extraRadius = 0)
    {
        double dx = p.X - Center.X, dz = p.Z - Center.Z;
        double d2 = dx * dx + dz * dz, radius = Shape.Radius * 1000 * aimScale + extraRadius;
        double reach = Range + extraRadius;
        double forward = Forward(p), lateral = Math.Abs(dx * Z - dz * X);
        return Shape.Mode switch
        {
            "self_instant" => d2 == 0,
            "auto_lock_range" => d2 <= reach * reach,
            "line_skillshot" => forward >= -extraRadius && forward <= reach && lateral <= radius,
            "cone_sector" => forward >= 0 && d2 <= reach * reach && lateral * Range <= forward * radius,
            "ground_circle" => d2 <= radius * radius,
            "self_ring" => d2 <= Math.Min(reach * reach, radius * radius),
            _ => false
        };
    }
}
