// Bande radioamatoriali HF + 6 m (limiti larghi, IARU Regione 1 inclusa) per il cambio automatico.
public class Band
{
    public readonly string Name;
    public readonly double LowMHz;
    public readonly double HighMHz;

    public Band(string name, double low, double high)
    {
        Name = name;
        LowMHz = low;
        HighMHz = high;
    }
}

public static class Bands
{
    public static readonly Band[] All = {
        new Band("160m", 1.800, 2.000),
        new Band("80m", 3.500, 4.000),
        new Band("60m", 5.250, 5.450),
        new Band("40m", 7.000, 7.300),
        new Band("30m", 10.100, 10.150),
        new Band("20m", 14.000, 14.350),
        new Band("17m", 18.068, 18.168),
        new Band("15m", 21.000, 21.450),
        new Band("12m", 24.890, 24.990),
        new Band("10m", 28.000, 29.700),
        new Band("6m", 50.000, 54.000),
    };

    /// <summary>Nome della banda che contiene la frequenza (MHz), oppure null.</summary>
    public static string Find(double mhz)
    {
        foreach (Band b in All)
            if (mhz >= b.LowMHz && mhz <= b.HighMHz) return b.Name;
        return null;
    }

    /// <summary>
    /// Normalizza in MHz: AetherSDR pubblica la frequenza della slice; per sicurezza
    /// si accettano anche kHz e Hz (valori &gt;= 1000 e &gt;= 1 000 000).
    /// </summary>
    public static double ToMHz(double value)
    {
        if (value >= 1000000) return value / 1000000.0;
        if (value >= 1000) return value / 1000.0;
        return value;
    }
}
