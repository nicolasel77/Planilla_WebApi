using System.Data;
using System.Data.SqlClient;
using System.Text.RegularExpressions;
using Planilla_WebApi.Services;

namespace Planilla_WebApi.Conexiones
{
    /// <summary>
    /// Panel de administración de balanzas. La API no se conecta a dbBalanza: desde dbDatos (192.168.1.11)
    /// ejecuta los procedimientos dbo.spWeb* de dbBalanza por el servidor vinculado
    /// (Reglas:Balanzas:ServidorVinculado, con "rpc out"). Esos procedimientos tienen las reglas
    /// (Balanza26/Oficina/sql/036_pedidos_web.sql).
    /// </summary>
    public class dbBalanzasAdmin
    {
        static readonly Regex NombreValido = new("^[A-Za-z0-9_.\\-]{1,128}$");
        readonly string cadena;

        public dbBalanzasAdmin(string cadenaConexion)
        {
            cadena = cadenaConexion;
        }

        // [BALANZAS].[dbBalanza].dbo.spWebX — el servidor y la base salen de appsettings, no del pedido
        static string Procedimiento(string nombre)
        {
            var r = Configuracion.Reglas.Balanzas;
            if (!NombreValido.IsMatch(r.ServidorVinculado) || !NombreValido.IsMatch(r.Base))
            {
                throw new InvalidOperationException("Reglas:Balanzas:ServidorVinculado o Base no son válidos en appsettings.json");
            }
            return $"[{r.ServidorVinculado}].[{r.Base}].dbo.{nombre}";
        }

        /// <summary>
        /// Ejecuta un spWeb* y devuelve todos sus resultados: una lista por resultado, una fila por renglón
        /// (columna → valor, con la primera letra en minúscula para el JSON).
        /// </summary>
        internal List<List<Dictionary<string, object?>>> Ejecutar(string nombre, params (string Nombre, object? Valor)[] parametros)
        {
            var resultados = new List<List<Dictionary<string, object?>>>();
            using var sql = new SqlConnection(cadena);
            using var cmd = sql.CreateCommand();
            cmd.CommandText = "EXEC " + Procedimiento(nombre) + " " + string.Join(", ", parametros.Select(p => "@" + p.Nombre));
            cmd.CommandTimeout = 60;
            foreach (var (n, v) in parametros)
            {
                cmd.Parameters.AddWithValue("@" + n, v ?? DBNull.Value);
            }
            sql.Open();
            using var rd = cmd.ExecuteReader();
            do
            {
                var filas = new List<Dictionary<string, object?>>();
                while (rd.Read())
                {
                    var fila = new Dictionary<string, object?>();
                    for (int i = 0; i < rd.FieldCount; i++)
                    {
                        var col = rd.GetName(i);
                        fila[char.ToLowerInvariant(col[0]) + col.Substring(1)] = rd.IsDBNull(i) ? null : rd.GetValue(i);
                    }
                    filas.Add(fila);
                }
                resultados.Add(filas);
            } while (rd.NextResult());
            return resultados;
        }

        /// <summary>Para los que guardan: (Problema, Id). Problema null = se guardó.</summary>
        internal (string? Problema, int? Id) Guardar(string nombre, params (string Nombre, object? Valor)[] parametros)
        {
            var r = Ejecutar(nombre, parametros);
            var fila = r.LastOrDefault(x => x.Count > 0)?.FirstOrDefault();
            if (fila == null)
            {
                return ("No hubo respuesta de la base de balanzas.", null);
            }
            var problema = fila.GetValueOrDefault("problema") as string;
            var id = fila.GetValueOrDefault("id");
            return (problema, id == null ? null : Convert.ToInt32(id));
        }
    }
}
