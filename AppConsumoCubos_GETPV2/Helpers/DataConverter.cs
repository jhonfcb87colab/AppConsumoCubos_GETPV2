namespace AppConsumoCubos_GETPV2.Helpers;

internal static class DataConverter
{
    public static object NullSafe(object value) =>
        value is null || value is DBNull ? DBNull.Value : value;

    // ADOMD devuelve medidas como double; NaN/Infinity se tratan como NULL
    public static object SafeDecimal(object value)
    {
        if (value is null || value is DBNull) return DBNull.Value;
        if (value is double d)
        {
            if (!double.IsFinite(d)) return DBNull.Value;
            try   { return (decimal)d; }
            catch { return DBNull.Value; }
        }
        try   { return Convert.ToDecimal(value); }
        catch { return DBNull.Value; }
    }
}
