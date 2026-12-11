namespace Planilla_WebApi.Modelos
{
    // Lo que manda Sistema-Web al panel de administración de balanzas (base de balanzas de la franquicia, procedimientos spWeb*)

    public class BalanzaEditar
    {
        public int idBalanza { get; set; }
        public string ip { get; set; } = "";
        public int puerto { get; set; } = 1001;
        public string? nombre { get; set; }
        public bool leerVentas { get; set; } = true;
        public bool activa { get; set; } = true;
    }

    public class ProductoBalanzaEditar
    {
        public int idProducto { get; set; }
        public int plu { get; set; }
        public string nombre { get; set; } = "";
        public bool pesable { get; set; } = true;
        public bool ver { get; set; } = true;
        public double multiplicador { get; set; } = 1;
        public int? idTipo { get; set; }
    }

    public class PrecioBalanza
    {
        public int id { get; set; }
        public decimal precio { get; set; }
    }

    public class PreciosBalanzaGuardar
    {
        public List<int> sucursales { get; set; } = new();
        public List<PrecioBalanza> precios { get; set; } = new();
        public bool enviar { get; set; }
    }

    public class EnvioBalanzaPedir
    {
        public string tipo { get; set; } = "P";   // P precios, S sincronizar
        public List<int> sucursales { get; set; } = new();
        public List<int>? productos { get; set; }
        public bool sobrantesEnCero { get; set; }
    }
}
