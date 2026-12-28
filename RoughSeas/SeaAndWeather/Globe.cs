using System;

namespace RoughSeas.SeaAndWeather;

public class Globe(Func<double, double> latitude, double blockMetres)
{
    public const double RotationPerSecond = 7.2921e-5;

    public double BlockMetres => blockMetres;

    public double Latitude(double z) => latitude(z);

    public double Degrees(double z) => latitude(z) * 90;

    public bool Northern(double z) => latitude(z) >= 0;

    /// <summary>2Ω sin φ, signed by the hemisphere. Where Z runs south X runs east; where vanilla's latitude turns Z north, the frame is mirrored and X runs west.</summary>
    public double Coriolis(double z) => 2 * RotationPerSecond * Math.Sin(Degrees(z) * Math.PI / 180);

    public int PolewardZ(double z) => Math.Abs(latitude(z + 1)) >= Math.Abs(latitude(z - 1)) ? 1 : -1;

    public int NorthZ(double z) => latitude(z + 1) >= latitude(z - 1) ? 1 : -1;

    public double Blocks(double metres) => metres / blockMetres;

    public double Metres(double blocks) => blocks * blockMetres;
}
