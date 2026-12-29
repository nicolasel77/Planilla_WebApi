namespace Planilla_WebApi.Modelos
{
    // Ventas de las balanzas de la franquicia (base propia, ver Scripts/Balanzas_Franquicia.sql)

    public class Balanzas_Resumen
    {
        public Balanzas_Totales totales { get; set; } = new();
        public List<Balanzas_Dia> dias { get; set; } = new();
        public List<Balanzas_Grupo> balanzas { get; set; } = new();
        public List<Balanzas_Grupo> turnos { get; set; } = new();
        public List<Balanzas_Producto> productos { get; set; } = new();
        public Balanzas_Estado estado { get; set; } = new();
    }

    public class Balanzas_Totales
    {
        public decimal importe { get; set; }
        public decimal kg { get; set; }
        public long unidades { get; set; }
        public long ventas { get; set; }
        public decimal importeSinProducto { get; set; }
        public decimal importeAnterior { get; set; }
        public decimal kgAnterior { get; set; }
        public long ventasAnterior { get; set; }
        public DateTime desdeAnterior { get; set; }
        public DateTime hastaAnterior { get; set; }
    }

    public class Balanzas_Dia
    {
        public DateTime fecha { get; set; }
        public decimal importe { get; set; }
        public decimal kg { get; set; }
        public long ventas { get; set; }
        public decimal? importeSemanaAnterior { get; set; }
    }

    // Una fila por balanza o por turno
    public class Balanzas_Grupo
    {
        public int id { get; set; }
        public string nombre { get; set; } = "";
        public decimal importe { get; set; }
        public decimal kg { get; set; }
        public long ventas { get; set; }
    }

    public class Balanzas_Producto
    {
        public int plu { get; set; }
        public string producto { get; set; } = "";
        public bool sinProducto { get; set; }
        public decimal importe { get; set; }
        public decimal kg { get; set; }
        public long unidades { get; set; }
        public long ventas { get; set; }
        public decimal? importeAnterior { get; set; }
    }

    public class Balanzas_Estado
    {
        public DateTime? ultimaLectura { get; set; }
        public string? errorLectura { get; set; }
        public DateTime? ultimaVenta { get; set; }
    }

    public class Balanzas_Sucursal
    {
        public int id { get; set; }
        public string nombre { get; set; } = "";
    }

    // POST api/Balanzas/SinPlu — importe vendido hoy sin PLU o sin pesar (pantalla principal de la sucursal)
    public class Balanzas_VentaSinPlu
    {
        public int sucursal { get; set; }
        public decimal importe { get; set; }
    }
}
