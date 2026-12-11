using Planilla_WebApi.Modelos;
using System.Data;
using System.Data.SqlClient;

namespace Planilla_WebApi.Conexiones
{
    // Ventas de las balanzas de la franquicia (dbo.spWebVentasResumen de su base de balanzas)
    public class dbBalanzas
    {
        readonly string cadena;

        public dbBalanzas(string cadenaConexion)
        {
            cadena = cadenaConexion;
        }

        // spWebVentasResumen devuelve 6 resultados: totales, días, balanzas, turnos, productos y estado de la lectura.
        internal Balanzas_Resumen Resumen(DateTime desde, DateTime hasta, int sucursal)
        {
            var r = new Balanzas_Resumen();
            using var sql = new SqlConnection(cadena);
            using var cmd = new SqlCommand("EXEC " + dbBalanzasAdmin.Procedimiento("spWebVentasResumen") + " @Desde, @Hasta, @IdSucursal", sql);
            cmd.Parameters.Add("@Desde", SqlDbType.Date).Value = desde.Date;
            cmd.Parameters.Add("@Hasta", SqlDbType.Date).Value = hasta.Date;
            cmd.Parameters.Add("@IdSucursal", SqlDbType.Int).Value = sucursal;
            sql.Open();
            using var rd = cmd.ExecuteReader();

            if (rd.Read())
            {
                r.totales = new Balanzas_Totales
                {
                    importe = Dec(rd, "Importe"),
                    kg = Dec(rd, "Kg"),
                    unidades = Lng(rd, "Unidades"),
                    ventas = Lng(rd, "Ventas"),
                    importeSinProducto = Dec(rd, "ImporteSinProducto"),
                    importeAnterior = Dec(rd, "ImporteAnterior"),
                    kgAnterior = Dec(rd, "KgAnterior"),
                    ventasAnterior = Lng(rd, "VentasAnterior"),
                    desdeAnterior = Convert.ToDateTime(rd["DesdeAnterior"]),
                    hastaAnterior = Convert.ToDateTime(rd["HastaAnterior"])
                };
            }

            rd.NextResult();
            while (rd.Read())
            {
                r.dias.Add(new Balanzas_Dia
                {
                    fecha = Convert.ToDateTime(rd["Fecha"]),
                    importe = Dec(rd, "Importe"),
                    kg = Dec(rd, "Kg"),
                    ventas = Lng(rd, "Ventas"),
                    importeSemanaAnterior = DecNull(rd, "ImporteSemanaAnterior")
                });
            }

            rd.NextResult();
            while (rd.Read())
            {
                r.balanzas.Add(Grupo(rd, "IdBalanza", "Balanza"));
            }

            rd.NextResult();
            while (rd.Read())
            {
                r.turnos.Add(Grupo(rd, "Horario", "Turno"));
            }

            rd.NextResult();
            while (rd.Read())
            {
                r.productos.Add(new Balanzas_Producto
                {
                    plu = Convert.ToInt32(rd["PLU"]),
                    producto = Convert.ToString(rd["Producto"]) ?? "",
                    sinProducto = Convert.ToBoolean(rd["SinProducto"]),
                    importe = Dec(rd, "Importe"),
                    kg = Dec(rd, "Kg"),
                    unidades = Lng(rd, "Unidades"),
                    ventas = Lng(rd, "Ventas"),
                    importeAnterior = DecNull(rd, "ImporteAnterior")
                });
            }

            rd.NextResult();
            if (rd.Read())
            {
                r.estado = new Balanzas_Estado
                {
                    ultimaLectura = rd["UltimaLectura"] == DBNull.Value ? null : Convert.ToDateTime(rd["UltimaLectura"]),
                    errorLectura = rd["ErrorLectura"] == DBNull.Value ? null : Convert.ToString(rd["ErrorLectura"]),
                    ultimaVenta = rd["UltimaVenta"] == DBNull.Value ? null : Convert.ToDateTime(rd["UltimaVenta"])
                };
            }
            return r;
        }

        // Sucursales que tienen alguna balanza activa (mismo número que en dbDatos).
        internal IList<Balanzas_Sucursal> Sucursales()
        {
            var r = new dbBalanzasAdmin(cadena).Ejecutar("spWebSucursales");
            var conBalanzas = r.Count > 1
                ? r[1].Where(b => Convert.ToBoolean(b["activa"])).Select(b => Convert.ToInt32(b["idSucursal"])).ToHashSet()
                : new HashSet<int>();
            return r[0]
                .Where(s => conBalanzas.Contains(Convert.ToInt32(s["idSucursal"])))
                .Select(s => new Balanzas_Sucursal { id = Convert.ToInt32(s["idSucursal"]), nombre = Convert.ToString(s["nombre"]) ?? "" })
                .ToList();
        }

        static Balanzas_Grupo Grupo(SqlDataReader rd, string id, string nombre) => new()
        {
            id = Convert.ToInt32(rd[id]),
            nombre = Convert.ToString(rd[nombre]) ?? "",
            importe = Dec(rd, "Importe"),
            kg = Dec(rd, "Kg"),
            ventas = Lng(rd, "Ventas")
        };

        static decimal Dec(SqlDataReader rd, string c) => rd[c] == DBNull.Value ? 0 : Convert.ToDecimal(rd[c]);
        static decimal? DecNull(SqlDataReader rd, string c) => rd[c] == DBNull.Value ? null : Convert.ToDecimal(rd[c]);
        static long Lng(SqlDataReader rd, string c) => rd[c] == DBNull.Value ? 0 : Convert.ToInt64(rd[c]);
    }
}
