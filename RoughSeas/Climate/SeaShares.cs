using System;

namespace RoughSeas.Climate;

public class SeaShares(IOceanMap ocean, OceanCalibration calibration)
{
    public double Of(int x, int z, int blocks)
    {
        var pixels = blocks / WorldOceanMap.PixelSize;
        var (pixelX, pixelZ) = ((int)Math.Floor((double)x / WorldOceanMap.PixelSize), (int)Math.Floor((double)z / WorldOceanMap.PixelSize));
        var sea = 0;
        for (var dz = 0; dz < pixels; dz++)
        for (var dx = 0; dx < pixels; dx++)
        {
            if (calibration.IsSea(ocean.At(pixelX + dx, pixelZ + dz))) sea++;
        }
        return (double)sea / (pixels * pixels);
    }
}
