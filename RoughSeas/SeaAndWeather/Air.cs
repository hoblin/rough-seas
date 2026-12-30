using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The air over one place at one moment: the pair of its two layers, <see cref="LowerAir"/> under <see cref="UpperAir"/>.
/// The layers are the model's own division by role, not the layers meteorology names: the lower air delivers heat and
/// water from the sea and the ground, the upper air stores the water, forms all the cloud of it and gives it back as rain,
/// and they part at the lower air's cloud base.
/// It owns no state of its own: each layer owns its state and is the only one to change it. The processes of a stretch
/// (the sea, the ground, the sky, the storms, the rain) are handed the pair and act on each layer through that layer's own
/// methods; the layers meet each other only through <see cref="CloudBase"/>. The pair answers one question that needs
/// both, how much water storms can draw from the air under a height (<see cref="TakeBelow"/>), and takes it from each
/// through its own methods.
/// </summary>
public sealed class Air(LowerAir lower, UpperAir upper)
{
    public LowerAir Lower { get; } = lower;

    public UpperAir Upper { get; } = upper;

    /// <summary>Gives up so much vapour, kg/m², out of its air below a height, of each layer by what it holds there, and says how much it could.</summary>
    public double TakeBelow(double kilograms, double metres)
    {
        var top = Upper.PascalsAt(metres);
        var lowerKg = (Upper.SurfacePascals - Upper.FootPascals) / Moisture.Gravity;
        var drawnKg = (Upper.SurfacePascals - Math.Max(top, Upper.FootPascals)) / Moisture.Gravity;
        var held = Lower.Humidity * drawnKg + Upper.Band(Upper.FootPascals, top).Vapour;
        if (held <= 0) return 0;
        var share = Math.Clamp(kilograms / held, 0, 1);
        if (lowerKg > 0) Lower.Dry(share * drawnKg / lowerKg);
        Upper.DryBelow(top, share);
        return held * share;
    }
}

/// <summary>
/// The delivering layer of the air over a place (see <see cref="Air"/>): all the air from the ground up to its cloud
/// base, as one mixed body. It is not the planetary boundary layer or the mixed layer meteorology names.
/// It owns its temperature, its day's warmth, its vapour and its fog's water, and is the only one to change them: the sea
/// mixes it (<see cref="MixWith"/>), the ground warms, cools and moistens it (<see cref="Follow"/>, <see cref="Stir"/>,
/// <see cref="Moisten"/>), a slope lifts it (<see cref="Climb"/>), the sky cools it (<see cref="Radiate"/>), storms draw
/// its vapour (<see cref="Dry"/>), rain evaporates into it (<see cref="Evaporate"/>), it comes to saturation at the ground
/// (<see cref="Settle"/>), and it takes its side of what crosses its cloud base (<see cref="Receive"/>).
/// Others read it through what it states: its potential temperature, its cloud base, how far it falls short of
/// saturation, whether the wind stirs it. It owns no depth: its depth is where the upper air's foot stands, which
/// <see cref="CloudBase"/> decides. Saturated at the ground it is fog, which delivers nothing and holds its water itself.
/// </summary>
public sealed class LowerAir(double celsius, double humidity, double dayKelvin = 0, double fog = 0)
{
    /// <summary>The temperature its travels have given it, without the day's warmth.</summary>
    public double Celsius { get; private set; } = celsius;

    /// <summary>The warmth the day's thermals have mixed through it, K.</summary>
    public double DayKelvin { get; private set; } = dayKelvin;

    /// <summary>Specific humidity, kg/kg.</summary>
    public double Humidity { get; private set; } = humidity;

    /// <summary>The water its fog holds, kg/kg.</summary>
    public double Fog { get; private set; } = fog;

    public bool Foggy => Fog > 0;

    public double WarmCelsius => Celsius + DayKelvin;

    /// <summary>How deep it stands while not in fog: up to where its air, lifted, condenses, and no higher than the top of the upper air.</summary>
    public double Metres(double surfacePascals, double topMetres) => Math.Min(topMetres, Moisture.CloudBaseMetres(WarmCelsius, Humidity, surfacePascals));

    public void MixWith(double celsius, double humidity, double share)
    {
        Celsius += (celsius - Celsius) * share;
        DayKelvin *= 1 - share;
        Humidity += (humidity - Humidity) * share;
    }

    public void Follow(double celsius, double share) => Celsius += (celsius - Celsius) * share;

    public void Stir(double groundKelvin, double share) => DayKelvin += Math.Max(0, groundKelvin - DayKelvin) * share;

    public void Radiate(double kelvin) => DayKelvin = Math.Max(0, DayKelvin - kelvin);

    public void Moisten(double humidity) => Humidity += humidity;

    public void Dry(double share) => Humidity *= 1 - share;

    /// <summary>
    /// Whether the wind stirs it from below though the surface cools it: its bulk Richardson number,
    /// g Δθ h / (θ U²), under the quarter over which stratified air turns turbulent (Miles 1961; Howard 1961).
    /// </summary>
    public bool StirredByWind(double windMps, double surfaceCelsius, double metres, double surfacePascals)
    {
        const double criticalRichardson = 0.25;
        var theta = Theta(surfacePascals);
        var below = (Moisture.Kelvin + surfaceCelsius) * Math.Pow(ReferencePascals / surfacePascals, Kappa);
        return windMps > 0 && Moisture.Gravity * (theta - below) * metres / (theta * windMps * windMps) < criticalRichardson;
    }

    /// <summary>Comes to saturation at the ground: what it holds beyond it condenses as fog, its fog evaporates where it holds less, and the latent heat warms or cools it, only 1 / (1 + (L / c_p) ∂q_s/∂T) of the excess coming out (Smith 1990).</summary>
    public void Settle(double surfacePascals)
    {
        var holds = Moisture.Saturation(WarmCelsius, surfacePascals);
        var perKelvin = Moisture.SaturationPerKelvin(WarmCelsius, surfacePascals);
        var condensed = Math.Max(-Fog, (Humidity - holds) / (1 + Moisture.LatentHeat / Moisture.SpecificHeat * perKelvin));
        Humidity -= condensed;
        Fog += condensed;
        Celsius += Moisture.LatentHeat / Moisture.SpecificHeat * condensed;
    }

    /// <summary>
    /// How much water so much of it, kg/m², takes up before it saturates, the cold of evaporating it counted,
    /// (q_s − q) / (1 + (L / c_p) ∂q_s/∂T): half what it lacks at the ground, since mixed up to its cloud base it lacks
    /// nothing at its top and its shortfall falls away evenly up to there.
    /// </summary>
    public double Shortfall(double kilograms, double surfacePascals) =>
        Math.Max(0, Moisture.Saturation(WarmCelsius, surfacePascals) - Humidity) / 2
        / (1 + Moisture.LatentHeat / Moisture.SpecificHeat * Moisture.SaturationPerKelvin(WarmCelsius, surfacePascals)) * kilograms;

    /// <summary>A slope lifts it whole, or lets it down: it cools by the dry adiabat as it rises, and warms as it sinks.</summary>
    public void Climb(double metres) => Celsius -= Moisture.DryLapse * metres;

    /// <summary>Takes so much evaporated rain, kg/m², into so much of it, cooled by the heat it took to evaporate.</summary>
    public void Evaporate(double water, double kilograms)
    {
        if (kilograms <= 0) return;
        Humidity += water / kilograms;
        Celsius -= Moisture.LatentHeat / Moisture.SpecificHeat * water / kilograms;
    }

    public double Take(double humidity)
    {
        var taken = Math.Clamp(humidity, 0, Humidity);
        Humidity -= taken;
        return taken;
    }

    /// <summary>Takes its side of what crosses its cloud base, each portion with its heat and its water: the air of a band it has grown into, and what entrainment trades.</summary>
    public void Receive(in Crossing crossing, double surfacePascals)
    {
        var (kg, own, mixed) = (crossing.LowerKg, crossing.LowerKg - crossing.BandKg, crossing.MixedKg);
        if (mixed <= 0) return;
        var (theta, humidity) = kg > 0
            ? ((Theta(surfacePascals) * own + crossing.BandThetaKg) / kg, (Humidity * own + crossing.BandVapour) / kg)
            : (Theta(surfacePascals), Humidity);
        var evaporated = (kg > 0 ? crossing.BandCloud / kg : 0) + crossing.EntrainedCloud / mixed;
        theta += -crossing.EntrainedThetaKg / mixed - Moisture.LatentHeat / Moisture.SpecificHeat * evaporated * Math.Pow(ReferencePascals / surfacePascals, Kappa);
        Humidity = Math.Max(0, humidity - crossing.EntrainedVapour / mixed + evaporated);
        Celsius = theta * Math.Pow(surfacePascals / ReferencePascals, Kappa) - Moisture.Kelvin - DayKelvin;
    }

    /// <summary>Its potential temperature, K: what it would come to brought to 1000 hPa with no heat exchanged, the same through all of it, mixed as it is.</summary>
    public double Theta(double surfacePascals) => (Moisture.Kelvin + WarmCelsius) * Math.Pow(ReferencePascals / surfacePascals, Kappa);

    private const double ReferencePascals = 100000;
    private const double Kappa = Moisture.DryGasConstant / Moisture.SpecificHeat;
}

/// <summary>A stretch of an air's way: where and when its middle is, the wind that carries it there, and what lifts it.</summary>
/// <param name="ConvergeMps">How fast it rises where winds meet, or sinks where they part, m/s, at the top of the friction layer.</param>
/// <param name="ClimbMps">How fast the slope under it lifts it.</param>
/// <param name="GlideMps">How fast a passing low lifts it over colder air.</param>
public readonly record struct AirStep(double X, double Z, double Hours, double WindX, double WindZ, double Seconds, Surface Under, double ConvergeMps, double ClimbMps, double GlideMps)
{
    /// <summary>The weight of the air's whole column there, Pa, as the pressure field has it; nothing where it isn't known, and the air keeps its own.</summary>
    public double SurfacePascals { get; init; }

    public double Mps => Math.Sqrt(WindX * WindX + WindZ * WindZ);

    public double RisingMps => ConvergeMps + ClimbMps + GlideMps;
}
