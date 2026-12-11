using Planilla_WebApi.Modelos;
using System.Data;
using System.Data.SqlClient;

namespace Planilla_WebApi.Conexiones
{
    // Ventas de las balanzas copiadas de dbBalanza (Scripts/Balanzas_Ventas.sql)
    public class dbBalanzas
    {
        readonly string cadena;

        public dbBalanzas(string cadenaConexion)
        {
            cadena = cadenaConexion;
        }

        // sp_Balanzas_Resumen devuelve 6 resultados: totales, días, balanzas, turnos, productos y estado de la copia.
        internal Balanzas_Resumen Resumen(DateTime desde, DateTime hasta, int sucursal)
        {
            var r = new Balanzas_Resumen();
            using var sql = new SqlConnection(cadena);
            using var cmd = new SqlCommand("dbo.sp_Balanzas_Resumen", sql) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.Add("@Desde", SqlDbType.Date).Value = desde.Date;
            cmd.Parameters.Add("@Hasta", SqlDbType.Date).Value = hasta.Date;
            cmd.Parameters.Add("@Sucursal", SqlDbType.Int).Value = sucursal;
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
                    ultimaCopia = rd["UltimaCopia"] == DBNull.Value ? null : Convert.ToDateTime(rd["UltimaCopia"]),
                    errorCopia = rd["ErrorCopia"] == DBNull.Value ? null : Convert.ToString(rd["ErrorCopia"]),
                    ultimaVenta = rd["UltimaVenta"] == DBNull.Value ? null : Convert.ToDateTime(rd["UltimaVenta"])
                };
            }
            return r;
        }

        // Sucursales de dbDatos que tienen balanzas (las que ya tienen la equivalencia cargada).
        internal IList<Balanzas_Sucursal> Sucursales()
        {
            var lista = new List<Balanzas_Sucursal>();
            using var sql = new SqlConnection(cadena);
            using var cmd = new SqlCommand(@"
                SELECT b.Id_Sucursal, MIN(ISNULL(s.Nombre, b.Nombre)) AS Nombre
                FROM dbo.Balanzas_Sucursales b
                LEFT JOIN dbo.Sucursales s ON s.Id = b.Id_Sucursal
                WHERE b.Id_Sucursal IS NOT NULL
                GROUP BY b.Id_Sucursal
                ORDER BY b.Id_Sucursal", sql);
            sql.Open();
            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                lista.Add(new Balanzas_Sucursal { id = rd.GetInt32(0), nombre = Convert.ToString(rd[1]) ?? "" });
            }
            return lista;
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
