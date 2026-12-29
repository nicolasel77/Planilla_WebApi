using System.Data;
using System.Data.SqlClient;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Planilla_WebApi.Services;

namespace Planilla_WebApi.Conexiones
{
    /// <summary>
    /// Balanzas de la franquicia. Con la conexión de siempre (192.168.1.11) ejecuta los procedimientos dbo.spWeb*
    /// de su base de balanzas (Reglas:Balanzas:Base, misma instancia que dbDatos). Esos procedimientos tienen las
    /// reglas (Balanza26/Oficina/sql/036_pedidos_web.sql); la API no toca las tablas.
    /// </summary>
    public class dbBalanzasAdmin
    {
        static readonly Regex NombreValido = new("^[A-Za-z0-9_.\\-]{1,128}$");
        readonly string cadena;

        public dbBalanzasAdmin(string cadenaConexion)
        {
            cadena = cadenaConexion;
        }

        // [dbBalanzaFranquicia].dbo.spWebX — la base sale de appsettings, no del pedido
        internal static string Procedimiento(string nombre)
        {
            var b = Configuracion.Reglas.Balanzas.Base;
            if (!NombreValido.IsMatch(b))
            {
                throw new InvalidOperationException("Reglas:Balanzas:Base no es válida en appsettings.json");
            }
            return $"[{b}].dbo.{nombre}";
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

        static DateTime ultimaSincronizacion = DateTime.MinValue;
        static readonly SemaphoreSlim sincronizando = new(1, 1);

        /// <summary>
        /// Copia productos y rubros de dbDatos (dbo.Productos y dbo.TipoProductos, los de Programa1) a la base de
        /// balanzas: id y PLU = Productos.Id. Lo hace como mucho una vez por minuto salvo forzar.
        /// Devuelve un aviso (por ejemplo, productos que quedaron sin PLU) o null.
        /// </summary>
        internal string? SincronizarProductos(bool forzar = false)
        {
            if (!forzar && DateTime.Now - ultimaSincronizacion < TimeSpan.FromMinutes(1))
            {
                return null;
            }
            sincronizando.Wait();
            try
            {
                if (!forzar && DateTime.Now - ultimaSincronizacion < TimeSpan.FromMinutes(1))
                {
                    return null;
                }
                var datos = new XElement("d");
                using (var sql = new SqlConnection(cadena))
                using (var cmd = new SqlCommand(@"SELECT Id, Nombre FROM dbo.TipoProductos;
                    SELECT Id, Nombre, Ver, Id_Tipo, Pesable, Multiplicador FROM dbo.Productos;", sql))
                {
                    sql.Open();
                    using var rd = cmd.ExecuteReader();
                    while (rd.Read())
                    {
                        datos.Add(new XElement("t", new XAttribute("id", Convert.ToInt32(rd["Id"])),
                            new XAttribute("n", Convert.ToString(rd["Nombre"]) ?? "")));
                    }
                    rd.NextResult();
                    while (rd.Read())
                    {
                        datos.Add(new XElement("p",
                            new XAttribute("id", Convert.ToInt32(rd["Id"])),
                            new XAttribute("n", Convert.ToString(rd["Nombre"]) ?? ""),
                            new XAttribute("v", rd["Ver"] != DBNull.Value && Convert.ToBoolean(rd["Ver"]) ? 1 : 0),
                            new XAttribute("t", rd["Id_Tipo"] == DBNull.Value ? 0 : Convert.ToInt32(rd["Id_Tipo"])),
                            new XAttribute("s", rd["Pesable"] != DBNull.Value && Convert.ToBoolean(rd["Pesable"]) ? 1 : 0),
                            new XAttribute("m", rd["Multiplicador"] == DBNull.Value ? 1 : Convert.ToDouble(rd["Multiplicador"]))));
                    }
                }
                var (problema, _) = Guardar("spWebSincronizarProductos", ("Datos", datos.ToString(SaveOptions.DisableFormatting)));
                ultimaSincronizacion = DateTime.Now;
                return problema;
            }
            finally
            {
                sincronizando.Release();
            }
        }

        static readonly Dictionary<int, DateTime> ultimosPrecios = new();

        /// <summary>Lista de precios que tiene cada sucursal en la base de balanzas: F franquicia (la de siempre) o V venta.</summary>
        static readonly Dictionary<int, string> listaSucursal = new();

        /// <summary>F (o vacío) precios de franquicia, V precios de venta. Otra cosa: null.</summary>
        internal static string? ListaValida(string? lista)
        {
            var l = string.IsNullOrWhiteSpace(lista) ? "F" : lista.Trim().ToUpperInvariant();
            return l == "F" || l == "V" ? l : null;
        }

        /// <summary>
        /// Copia a la base de balanzas los precios de hoy de esas sucursales: de franquicia (dbDatos: dbo.f_Precio_fr,
        /// tabla Precios_Franquicia) o de venta (dbo.f_Precio) si en el último envío se eligió esa lista (o lista = "V").
        /// Cada sucursal, como mucho una vez por minuto salvo forzar. Devuelve cuántos precios cambiaron.
        /// </summary>
        internal int SincronizarPrecios(IEnumerable<int> sucursales, bool forzar = false, string? lista = null)
        {
            sincronizando.Wait();
            try
            {
                if (lista != null)
                {
                    // Desde un envío: esas sucursales quedan con esa lista hasta el próximo envío
                    foreach (var suc in sucursales.Where(s => s > 0)) { listaSucursal[suc] = lista; }
                }
                var pendientes = sucursales.Where(s => s > 0).Distinct()
                    .Where(s => forzar || !ultimosPrecios.TryGetValue(s, out var u) || DateTime.Now - u >= TimeSpan.FromMinutes(1))
                    .ToList();
                if (pendientes.Count == 0)
                {
                    return 0;
                }
                var datos = new XElement("d");
                using (var sql = new SqlConnection(cadena))
                {
                    sql.Open();
                    foreach (var suc in pendientes)
                    {
                        var funcion = listaSucursal.TryGetValue(suc, out var l) && l == "V" ? "dbo.f_Precio" : "dbo.f_Precio_fr";
                        using var cmd = new SqlCommand(
                            $"SELECT P.Id, {funcion}(GETDATE(), @suc, P.Id) AS Precio FROM dbo.Productos P WHERE P.Ver = 1", sql);
                        cmd.Parameters.AddWithValue("@suc", suc);
                        using var rd = cmd.ExecuteReader();
                        while (rd.Read())
                        {
                            if (rd["Precio"] == DBNull.Value) continue;
                            var precio = Convert.ToDecimal(rd["Precio"]);
                            if (precio <= 0) continue;
                            datos.Add(new XElement("r", new XAttribute("s", suc), new XAttribute("p", Convert.ToInt32(rd["Id"])),
                                new XAttribute("v", precio.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))));
                        }
                    }
                }
                var (_, cambiados) = Guardar("spWebSincronizarPrecios", ("Datos", datos.ToString(SaveOptions.DisableFormatting)));
                foreach (var suc in pendientes) { ultimosPrecios[suc] = DateTime.Now; }
                return cambiados ?? 0;
            }
            finally
            {
                sincronizando.Release();
            }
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
