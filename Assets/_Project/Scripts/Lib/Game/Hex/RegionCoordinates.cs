using BitCraft.Spacetime;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

public struct RegionCoordinates : IEquatable<RegionCoordinates>
{
    public byte X, Z;

    //Indices start at 1 (0 is reserved for global module)
    public static RegionCoordinates FromRegionIndex(byte regionIndex, byte regionCountSqrt)
    {
        return new RegionCoordinates()
        {
            X = (byte)((regionIndex - 1) % regionCountSqrt),
            Z = (byte)((regionIndex - 1) / regionCountSqrt),
        };
    }

    public static RegionCoordinates FromRegionIndex(WorldRegionState regionState)
    {
        return FromRegionIndex(regionState.RegionIndex, regionState.RegionCountSqrt);
    }

    public byte ToRegionIndex(byte? regionCountSqrt = null)
    {
        var sqrt = regionCountSqrt ?? SpacetimeService.conn.Db.WorldRegionState.Iter().FirstOrDefault()?.RegionCountSqrt ?? 1;
        return (byte)(Z * sqrt + X + 1);
    }

    public static bool operator ==(RegionCoordinates a, RegionCoordinates b)
    {
        return a.X == b.X && a.Z == b.Z;
    }

    public static bool operator !=(RegionCoordinates a, RegionCoordinates b)
    {
        return !(a == b);
    }

    public bool Equals(RegionCoordinates other) => this == other;
    public override bool Equals(object obj) => obj is RegionCoordinates other && Equals(other);
    public override int GetHashCode() => (X << 8) | Z;
}