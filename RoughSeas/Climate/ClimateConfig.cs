namespace RoughSeas.Climate;

public class ClimateConfig
{
    public OceanConfig Ocean = new();
    public StaticMapConfig Map = new();
    public SeasonsConfig Seasons = new();
}

public class OceanConfig
{
    public int DefaultSeaFrom;
    public int CalibrationSamples;
}

public class StaticMapConfig
{
    public int CellBlocks;
    public int SyncRadiusCells;
    public double SyncSeconds;
}

public class SeasonsConfig
{
    public double SeaGainCelsiusPerKilowatt;
    public double SeaLagDays;
    public double DaysPerRealYear;
    public double SolarConstantWattsPerSquareMetre;
    public double AxialTiltDegrees;
    public double SeawaterFreezingCelsius;
}
