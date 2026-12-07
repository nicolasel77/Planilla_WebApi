using Planilla_WebApi.Services;
using Planilla_WebApi.Modelos;
using System.Data;
using System.Data.SqlClient;

namespace Planilla_WebApi.Conexiones
{
    // Resumen por empleado de una sucursal y semana. Usa el procedimiento que ya existe
    // (dbEmpleados.dbo.sp_Retiros), el mismo que usa el programa Retiros de escritorio.
    public class dbResumenRetiros
    {
        readonly string cadenaConexion;

        // Usa la cadena "DefaultConnection" de appsettings.json
        public dbResumenRetiros(string cadenaConexion)
        {
            this.cadenaConexion = cadenaConexion;
        }

        internal IList<Resumen_Retiro> Resumen(int sucursal, DateTime semana)
        {
            var lista = new List<Resumen_Retiro>();
            var dt = new DataTable();

            using (var sql = new SqlConnection(cadenaConexion))
            using (var cmd = sql.CreateCommand())
            {
                // Parámetros en el orden del procedimiento: sucursal, semana (lunes), empleado (0 = todos)
                cmd.CommandText = "EXEC dbEmpleados.dbo.sp_Retiros @suc, @semana, @empleado";
                cmd.Parameters.Add("@suc", SqlDbType.Int).Value = sucursal;
                cmd.Parameters.Add("@semana", SqlDbType.DateTime).Value = semana.Date;
                cmd.Parameters.Add("@empleado", SqlDbType.Int).Value = 0;

                sql.Open();
                using (var da = new SqlDataAdapter(cmd))
                {
                    da.Fill(dt);
                }
            }

            var reglas = Configuracion.Reglas.Empleados;
            foreach (DataRow r in dt.Rows)
            {
                lista.Add(new Resumen_Retiro
                {
                    Id = Convert.ToInt32(Valor(r, "Id")),
                    Nombre = r.Table.Columns.Contains("Nombre") ? r["Nombre"].ToString() ?? "" : "",
                    // El procedimiento trae el sueldo mensual; cobran por semana:
                    // semanal = mensual * DiasSemana / DiasMes (Reglas:Empleados:ResumenSueldoDiasSemana / ResumenSueldoDiasMes)
                    Sueldo = Math.Round(SueldoMes(r, semana) * reglas.ResumenSueldoDiasSemana / reglas.ResumenSueldoDiasMes),
                    Descuentos = Valor(r, "Descuentos"),
                    Saldo_Ant = Valor(r, "Saldo_Ant"),
                    // Franco = valor del día = sueldo mensual / DiasMes (el procedimiento lo divide por 7)
                    Franco = Math.Round(SueldoMes(r, semana) / reglas.ResumenSueldoDiasMes),
                    Ret_Fr = Valor(r, "Ret_Fr"),
                    Aguinaldo = Valor(r, "Aguinaldo"),
                    Retiro_Ag = Valor(r, "Retiro_Ag")
                });
            }

            // "Retiro" = solo los retiros de sueldo de la semana en la sucursal (Reglas:Empleados:ResumenTiposSueldo).
            // Franco, feriado trabajado, bono, etc. son "Extras": se muestran aparte y no entran en el saldo.
            // Aguinaldo y vacaciones (ResumenTiposNoRetiro) y descuentos (ResumenTiposDescuento, ya están
            // en la columna Descuentos) no van en ninguno de los dos.
            // Ajustes (ResumenTiposAjuste) van en su columna y se restan del saldo igual que un descuento.
            // Empleados de otra sucursal (ej. la 100, los que rotan) que retiraron en esta: sp_Retiros no los
            // trae porque filtra por la sucursal del empleado. Se muestra su cuenta completa de la semana:
            // sueldo, descuentos y saldo anterior de su sucursal, y retiros de TODAS las sucursales.
            foreach (var (empleado, nombre, retiro, ajustes, extras) in RetirosSemana(sucursal, 0, semana))
            {
                var fila = lista.FirstOrDefault(x => x.Id == empleado);
                if (fila == null)
                {
                    lista.Add(FilaOtraSucursal(empleado, nombre, semana));
                    continue;
                }
                fila.Retiro = retiro;
                fila.Ajustes = ajustes;
                fila.Extras = extras;
            }

            foreach (var fila in lista)
            {
                // Sueldo semanal - retiros de sueldo - Descuentos - Ajustes + Saldo_Ant (los extras no cuentan)
                fila.Saldo = fila.Sueldo - fila.Retiro - fila.Descuentos - fila.Ajustes + fila.Saldo_Ant;
            }

            return lista.OrderBy(x => x.Nombre).ToList();
        }

        // Por empleado: total de retiros de sueldo, de ajustes y de extras de la semana
        // De una sucursal (sucursal > 0) y/o de un empleado en todas las sucursales (empleado > 0)
        private List<(int Empleado, string Nombre, double Retiro, double Ajustes, double Extras)> RetirosSemana(int sucursal, int empleado, DateTime semana)
        {
            var lista = new List<(int, string, double, double, double)>();
            var reglas = Configuracion.Reglas.Empleados;

            using var sql = new SqlConnection(cadenaConexion);
            using var cmd = sql.CreateCommand();
            string sueldo = SqlLista.In(cmd.Parameters, "Tipo", "sueldo", reglas.ResumenTiposSueldo!);
            string ajuste = SqlLista.In(cmd.Parameters, "Tipo", "ajuste", reglas.ResumenTiposAjuste!);
            string excluidos = SqlLista.NotIn(cmd.Parameters, "Tipo", "tipo",
                reglas.ResumenTiposNoRetiro!.Concat(reglas.ResumenTiposDescuento!));
            cmd.CommandText =
                "SELECT Empleado, MAX(Nombre) Nombre, " +
                $"SUM(CASE WHEN {sueldo} THEN Importe ELSE 0 END) Retiro, " +
                $"SUM(CASE WHEN {ajuste} THEN Importe ELSE 0 END) Ajustes, " +
                $"SUM(CASE WHEN {sueldo} OR {ajuste} THEN 0 ELSE Importe END) Extras " +
                "FROM dbEmpleados.dbo.vw_Retiros " +
                "WHERE (@sucursal = 0 OR Suc=@sucursal) AND (@empleado = 0 OR Empleado=@empleado) AND Semana BETWEEN @semana AND DATEADD(HOUR, @horaCierre, DATEADD(D, 6, @semana)) " +
                $"AND {excluidos} GROUP BY Empleado";
            cmd.Parameters.Add("@sucursal", SqlDbType.Int).Value = sucursal;
            cmd.Parameters.Add("@empleado", SqlDbType.Int).Value = empleado;
            cmd.Parameters.Add("@semana", SqlDbType.DateTime).Value = semana.Date;
            cmd.Parameters.Add("@horaCierre", SqlDbType.Int).Value = reglas.RetirosHoraCierreSemana;

            sql.Open();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                lista.Add((Convert.ToInt32(reader["Empleado"]),
                           reader["Nombre"]?.ToString() ?? "",
                           reader["Retiro"] == DBNull.Value ? 0 : Convert.ToDouble(reader["Retiro"]),
                           reader["Ajustes"] == DBNull.Value ? 0 : Convert.ToDouble(reader["Ajustes"]),
                           reader["Extras"] == DBNull.Value ? 0 : Convert.ToDouble(reader["Extras"])));
            }
            return lista;
        }

        // Fila de un empleado de otra sucursal: su cuenta completa de la semana
        Resumen_Retiro FilaOtraSucursal(int empleado, string nombre, DateTime semana)
        {
            var reglas = Configuracion.Reglas.Empleados;
            int sucEmp = 0;
            var dt = new DataTable();
            using (var sql = new SqlConnection(cadenaConexion))
            {
                sql.Open();
                using (var cmd = sql.CreateCommand())
                {
                    cmd.CommandText = "SELECT Suc FROM dbEmpleados.dbo.Empleados WHERE Id=@id";
                    cmd.Parameters.Add("@id", SqlDbType.Int).Value = empleado;
                    object? o = cmd.ExecuteScalar();
                    if (o != null && o != DBNull.Value) sucEmp = Convert.ToInt32(o);
                }
                using (var cmd = sql.CreateCommand())
                {
                    cmd.CommandText = "EXEC dbEmpleados.dbo.sp_Retiros @suc, @semana, @empleado";
                    cmd.Parameters.Add("@suc", SqlDbType.Int).Value = sucEmp;
                    cmd.Parameters.Add("@semana", SqlDbType.DateTime).Value = semana.Date;
                    cmd.Parameters.Add("@empleado", SqlDbType.Int).Value = empleado;
                    using var da = new SqlDataAdapter(cmd);
                    da.Fill(dt);
                }
            }

            DataRow? r = dt.Rows.Cast<DataRow>().FirstOrDefault(x => Convert.ToInt32(Valor(x, "Id")) == empleado);
            double mensual = r != null ? SueldoMes(r, semana) : SueldoMes(empleado, semana);
            var fila = new Resumen_Retiro
            {
                Id = empleado,
                Nombre = sucEmp > 0 ? $"{nombre} (suc. {sucEmp})" : nombre,
                Sueldo = Math.Round(mensual * reglas.ResumenSueldoDiasSemana / reglas.ResumenSueldoDiasMes),
                Franco = Math.Round(mensual / reglas.ResumenSueldoDiasMes),
                Descuentos = r != null ? Valor(r, "Descuentos") : 0,
                Saldo_Ant = r != null ? Valor(r, "Saldo_Ant") : 0
            };
            foreach (var (_, _, retiro, ajustes, extras) in RetirosSemana(0, empleado, semana))
            {
                fila.Retiro = retiro;
                fila.Ajustes = ajustes;
                fila.Extras = extras;
            }
            return fila;
        }

        // Sueldo mensual de la fila de sp_Retiros. El procedimiento toma el sueldo con fecha <= lunes,
        // así que a las altas con el sueldo cargado después del lunes les da 0: en ese caso se busca aparte.
        double SueldoMes(DataRow r, DateTime semana)
        {
            double mensual = Valor(r, "Sueldo");
            return mensual != 0 ? mensual : SueldoMes(Convert.ToInt32(Valor(r, "Id")), semana);
        }

        // Último Sueldo Mes (Reglas:Empleados:ResumenTipoSueldoMes) hasta el domingo de la semana; si no hay, el primero que tenga
        double SueldoMes(int empleado, DateTime semana)
        {
            using var sql = new SqlConnection(cadenaConexion);
            using var cmd = sql.CreateCommand();
            cmd.CommandText =
                "SELECT TOP 1 ISNULL(Sueldo, 0) FROM dbEmpleados.dbo.Sueldos WHERE Empleado=@empleado AND Tipo=@tipo " +
                "ORDER BY CASE WHEN Fecha<=@hasta THEN 0 ELSE 1 END, CASE WHEN Fecha<=@hasta THEN Fecha END DESC, Fecha";
            cmd.Parameters.Add("@empleado", SqlDbType.Int).Value = empleado;
            cmd.Parameters.Add("@tipo", SqlDbType.Int).Value = Configuracion.Reglas.Empleados.ResumenTipoSueldoMes;
            cmd.Parameters.Add("@hasta", SqlDbType.DateTime).Value = semana.Date.AddDays(6);
            sql.Open();
            object? d = cmd.ExecuteScalar();
            return d == null || d == DBNull.Value ? 0 : Convert.ToDouble(d);
        }

        // Número de la columna, o 0 si no existe o viene vacía
        static double Valor(DataRow r, string columna)
        {
            if (!r.Table.Columns.Contains(columna) || r[columna] == DBNull.Value)
            {
                return 0;
            }
            return Convert.ToDouble(r[columna]);
        }
    }
}
