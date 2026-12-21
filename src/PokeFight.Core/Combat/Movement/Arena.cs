namespace PokeFight.Core.Combat.Movement;

// All coordinates and dimensions are integral millimetres. X/Z denote a unit's centre.
public readonly record struct Position(int X, int Y, int Z);
public readonly record struct Obstacle(int MinX, int MaxX, int MinZ, int MaxZ, int Height);

public sealed class Arena
{
    public const int Radius = 350;
    private readonly int _limit;
    private readonly Obstacle[] _blocks;

    public Arena(int halfSize = 20000, params Obstacle[] obstacles)
    {
        if (halfSize is <= Radius or > 1_000_000) throw new ArgumentOutOfRangeException(nameof(halfSize));
        _limit = halfSize - Radius;
        _blocks = obstacles.ToArray();
        foreach (var b in _blocks)
            if (b.MinX >= b.MaxX || b.MinZ >= b.MaxZ || b.Height is <= 0 or > 100000 ||
                b.MinX < -halfSize || b.MinZ < -halfSize || b.MaxX > halfSize || b.MaxZ > halfSize)
                throw new ArgumentOutOfRangeException(nameof(obstacles));
    }

    internal int Floor(int x, int z, int radius = Radius)
    {
        int height = 0;
        foreach (var b in _blocks)
            if (x > b.MinX - radius && x < b.MaxX + radius && z > b.MinZ - radius && z < b.MaxZ + radius)
                height = Math.Max(height, b.Height);
        return height;
    }

    internal int Clamp(int value, int radius = Radius)
    {
        int limit = Math.Max(0, _limit + Radius - radius);
        return Math.Clamp(value, -limit, limit);
    }

    internal Position Spawn(int x, int z, int hover)
    {
        if (x < -_limit || x > _limit || z < -_limit || z > _limit) throw new ArgumentOutOfRangeException(nameof(x));
        return new(x, Math.Max(hover, Floor(x, z)), z);
    }

    // Sweep each axis in a fixed order, allowing slides without tunnelling through thin obstacles.
    internal int Sweep(int start, int other, int delta, int feet, bool xAxis, int radius = Radius)
    {
        int end = Clamp(start + delta, radius);
        foreach (var b in _blocks)
        {
            if (feet >= b.Height || other <= (xAxis ? b.MinZ : b.MinX) - radius ||
                other >= (xAxis ? b.MaxZ : b.MaxX) + radius) continue;
            int min = (xAxis ? b.MinX : b.MinZ) - radius;
            int max = (xAxis ? b.MaxX : b.MaxZ) + radius;
            if (start <= min && end > min) end = min;
            if (start >= max && end < max) end = max;
        }
        return end;
    }
}
