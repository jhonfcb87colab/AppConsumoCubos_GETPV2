using Microsoft.AnalysisServices.AdomdClient;
using System.Data;

namespace AppConsumoCubos_GETPV2.Services;

internal sealed class OlapRepository : IDisposable
{
    private readonly AdomdConnection _conn;

    public OlapRepository(string connectionString)
    {
        _conn = new AdomdConnection(connectionString);
        _conn.Open();
    }

    public DataTable ExecuteMdx(string mdx)
    {
        using var cmd = new AdomdCommand(mdx, _conn);
        var result = new DataTable();
        new AdomdDataAdapter(cmd).Fill(result);
        return result;
    }

    public void Dispose() => _conn.Dispose();
}
