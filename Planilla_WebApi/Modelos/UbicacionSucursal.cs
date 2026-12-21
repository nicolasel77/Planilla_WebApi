namespace Planilla_WebApi.Modelos
{
    /// <summary>Ubicación de una sucursal para el mapa de ventas (Sucursales.Latitud y Longitud).</summary>
    public class UbicacionSucursal
    {
        public int Suc { get; set; }
        public string? Nombre { get; set; }
        public double Latitud { get; set; }
        public double Longitud { get; set; }
    }
}
