namespace Planilla_WebApi.Modelos
{
    /// <summary>Venta de una sucursal en una semana (fila de vw_Estadisticas_Sucursal) para el mapa de calor.</summary>
    public class MapaCalor
    {
        public DateTime Semana { get; set; }
        public int Suc { get; set; }
        public string? Nombre { get; set; }
        public bool Ver { get; set; }
        public double Carne { get; set; }
        public double Pollo { get; set; }
        public double Clientes { get; set; }
        public double Balance { get; set; }
    }
}
