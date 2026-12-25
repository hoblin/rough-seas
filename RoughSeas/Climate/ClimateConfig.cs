namespace RoughSeas.Climate;

public class ClimateConfig
{
    public double RealPolarEquatorMetres;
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
    public double MaritimeReachKm;
    public double KernelReaches;
    public double SamplesPerReach;
    public double TaperReaches;
    public int WarmBlocks;
    public int SyncRadiusCells;
    public double SyncSeconds;
}

public class SeasonsConfig
{
    public double SeaGainRatio;
    public double SeaLagDays;
    public double DaysPerRealYear;
}
