using Planilla_WebApi.Modelos;
using System.Data;
using System.Data.SqlClient;
using System.Reflection.Metadata;

using Planilla_WebApi.Services;

namespace Planilla_WebApi.Conexiones
{
    public class dbAnalisis
    {

        SqlConnection sql = new SqlConnection(Configuracion.Conexion);

        public IEnumerable<Ventas>? VentaAnuales(int tipo, bool mostrarSuc)
        {
            string sSuc = mostrarSuc ? ", Suc" : "";

            string cadena = $"SELECT YEAR(Fecha) AS Año{sSuc}, " +
                $"FORMAT(SUM(Kilos), 'N0', 'es-ES') AS TotalKilos " +
                $"FROM vw_VentaProductos " +
                $"WHERE YEAR(Fecha) >= @desde " +
                $"GROUP BY YEAR(Fecha){sSuc} " +
                $"ORDER BY Año{sSuc}";
            if (tipo > 0)
            {
                cadena = $"SELECT YEAR(Fecha) AS Año{sSuc}, " +
                $"FORMAT(SUM(Kilos), 'N0', 'es-ES') AS TotalKilos " +
                $"FROM vw_VentaProductos " +
                $"WHERE YEAR(Fecha) >= @desde AND Tipo=@tipo " +
                $"GROUP BY YEAR(Fecha){sSuc} " +
                $"ORDER BY Año{sSuc}";
            }
            sql.Open();
            SqlCommand cmd = new SqlCommand(cadena, sql);
            // Primer año configurable en appsettings.json: Reglas:Analisis:VentasAnualesDesde
            cmd.Parameters.AddWithValue("@desde", Configuracion.Reglas.Analisis.VentasAnualesDesde);
            cmd.Parameters.AddWithValue("@tipo", tipo);
            cmd.CommandType = CommandType.Text;
            List<Ventas> _Ventas = new();
            try
            {
                SqlDataReader dr = cmd.ExecuteReader();
                while (dr.Read())
                {

                    if (!mostrarSuc)
                    {
                        _Ventas.Add(new()
                        {
                            Tipo = Convert.ToInt32(dr["Año"]),
                            Kilos = Convert.ToSingle(dr["TotalKilos"])
                        });
                    }
                    else
                    {
                        _Ventas.Add(new()
                        {
                            Id_Sucursales = Convert.ToInt32(dr["Suc"]),
                            Tipo = Convert.ToInt32(dr["Año"]),
                            Kilos = Convert.ToSingle(dr["TotalKilos"])
                        });
                    }
                        ;
                }
                dr.Close();
                sql.Close();
                return _Ventas;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                _Ventas = null;
                return _Ventas;
            }
        }

        public IEnumerable<Analisis>? Analisis(DateTime fecha, int suc = 0)
        {
            var dt = new DataTable("Datos");

            try
            {
                SqlParameter p1 = new SqlParameter();
                p1.ParameterName = "Suc";
                if (suc <= 0)
                {
                    p1.Value = 0;
                }
                else
                {
                    p1.Value = suc;
                }

                SqlParameter p2 = new SqlParameter();
                p2.ParameterName = "F1";
                p2.Value = fecha;

                SqlParameter p3 = new SqlParameter();
                p3.ParameterName = "Cant";
                p3.Value = Configuracion.Reglas.Analisis.CantidadSemanas;

                SqlParameter[] parameter = new SqlParameter[] { p1, p2, p3 };

                sql.Open();
                SqlCommand cmd = new SqlCommand("dbo.sp_Analisis", sql);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddRange(parameter);

                SqlDataAdapter daAdapt = new SqlDataAdapter(cmd);
                daAdapt.Fill(dt);

                List<Analisis> _Analisis = new();
                foreach (DataRow dr in dt.Rows)
                {
                    _Analisis.Add(new()
                    {
                        Suc = Convert.ToInt32(dr["Suc"]),
                        Balance = Convert.ToSingle(dr["Balance"]),
                        Empleados = Convert.ToSingle(dr["Empleados"]),
                        Gastos = Convert.ToSingle(dr["Gastos"]),
                        Insumos = Convert.ToSingle(dr["Insumos"]),
                        Descartes = Convert.ToSingle(dr["Descartes"]),
                        Ofertas = Convert.ToSingle(dr["Ofertas"]),
                        Traslados = Convert.ToSingle(dr["Traslados"]),
                        Reintegros = Convert.ToSingle(dr["Reintegros"]),
                        Gasto_Tes = Convert.ToSingle(dr["Gasto_Tesoreria"]),
                        Mantenimiento = Convert.ToSingle(dr["Mantenimiento"]),
                        Gasto_Emp = Convert.ToSingle(dr["Gasto_Emp"]),
                        Empleados_Emp = Convert.ToSingle(dr["Empleados_Emp"]),
                        Cant = Convert.ToInt32(dr["Cant"]),
                        Ganancia = Convert.ToSingle(dr["Ganancia"]),
                        Resultado = Convert.ToSingle(dr["Resultado"])
                    });
                }
                return _Analisis;
            }
            catch (Exception er)
            {
                Console.WriteLine("Error en la consulta:" + er.Message);
                dt = null;
            }
            return null;
        }
            /// <summary>
        /// Venta semanal de cada sucursal propia entre dos semanas, para el mapa de calor
        /// (misma vista que usa Programa1 en Resumen de Sucursales).
        /// </summary>
        public IList<MapaCalor> MapaCalor(DateTime desde, DateTime hasta)
        {
            var lista = new List<MapaCalor>();
            using var con = new SqlConnection(Configuracion.Conexion);
            using var cmd = new SqlCommand(
                "SELECT E.Semana, E.ID_Sucursales, S.Nombre, S.Ver, E.Carne, E.Pollo, E.Clientes, E.Balance " +
                "FROM vw_Estadisticas_Sucursal E INNER JOIN Sucursales S ON S.Id = E.ID_Sucursales " +
                "WHERE S.Propio = 1 AND E.Semana BETWEEN @desde AND @hasta " +
                "ORDER BY E.ID_Sucursales, E.Semana", con);
            cmd.Parameters.Add("@desde", SqlDbType.Date).Value = desde.Date;
            cmd.Parameters.Add("@hasta", SqlDbType.Date).Value = hasta.Date;

            con.Open();
            using var dr = cmd.ExecuteReader();
            while (dr.Read())
            {
                lista.Add(new MapaCalor
                {
                    Semana = Convert.ToDateTime(dr["Semana"]),
                    Suc = Convert.ToInt32(dr["ID_Sucursales"]),
                    Nombre = dr["Nombre"] == DBNull.Value ? "" : dr["Nombre"].ToString()!.Trim(),
                    Ver = dr["Ver"] != DBNull.Value && Convert.ToBoolean(dr["Ver"]),
                    Carne = Numero(dr["Carne"]),
                    Pollo = Numero(dr["Pollo"]),
                    Clientes = Numero(dr["Clientes"]),
                    Balance = Numero(dr["Balance"])
                });
            }
            return lista;
        }

        /// <summary>
        /// Sucursales propias con ubicación cargada (columnas Latitud y Longitud de Sucursales,
        /// Scripts/Sucursales_Ubicacion.sql). Si el script no se corrió todavía, devuelve null.
        /// </summary>
        public IList<UbicacionSucursal>? Ubicaciones()
        {
            var lista = new List<UbicacionSucursal>();
            using var con = new SqlConnection(Configuracion.Conexion);
            con.Open();

            using (var chequeo = new SqlCommand("SELECT CASE WHEN COL_LENGTH('dbo.Sucursales', 'Latitud') IS NULL OR COL_LENGTH('dbo.Sucursales', 'Longitud') IS NULL THEN 0 ELSE 1 END", con))
            {
                if (Convert.ToInt32(chequeo.ExecuteScalar()) == 0) return null;
            }

            using var cmd = new SqlCommand(
                "SELECT Id, Nombre, Latitud, Longitud FROM Sucursales " +
                "WHERE Propio = 1 AND Latitud IS NOT NULL AND Longitud IS NOT NULL ORDER BY Id", con);
            using var dr = cmd.ExecuteReader();
            while (dr.Read())
            {
                lista.Add(new UbicacionSucursal
                {
                    Suc = Convert.ToInt32(dr["Id"]),
                    Nombre = dr["Nombre"] == DBNull.Value ? "" : dr["Nombre"].ToString()!.Trim(),
                    Latitud = Convert.ToDouble(dr["Latitud"]),
                    Longitud = Convert.ToDouble(dr["Longitud"])
                });
            }
            return lista;
        }

        private static double Numero(object valor)
        {
            return valor == DBNull.Value ? 0 : Convert.ToDouble(valor);
        }
    }
}
