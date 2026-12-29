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

    public class EnvioBalanzaPedir
    {
        public string tipo { get; set; } = "P";   // P precios, S sincronizar
        public List<int> sucursales { get; set; } = new();
        public List<int>? productos { get; set; }
        public bool sobrantesEnCero { get; set; }
        public string? lista { get; set; }        // F precios de franquicia (si no viene), V precios de venta
    }

    // Configuración de las balanzas (Balanza26/Oficina/sql/039_configuracion_web.sql)

    public class TeclaBalanzaGuardar
    {
        public string tecla { get; set; } = "";
        public int nivel { get; set; } = 1;
        public int entidad { get; set; } = 5;     // 5 producto, 7 vendedor, 99 función
        public int codigo1 { get; set; }
        public int codigo2 { get; set; }
    }

    public class MensajeBalanzaGuardar
    {
        public int codigo { get; set; }           // 0 = nuevo
        public string texto { get; set; } = "";
    }

    public class TiemposPublicidadGuardar
    {
        public int espera { get; set; } = 30;
        public int duracion { get; set; } = 5;
        public bool pantallaCompleta { get; set; }
    }

    public class EmpresaBalanzaGuardar
    {
        public int idSucursal { get; set; }
        public int codigo { get; set; } = 1;
        public string nombre { get; set; } = "";
        public string direccion { get; set; } = "";
    }

    public class OpcionesBalanzaGuardar
    {
        public int nivelImpresion { get; set; } = 3;
        public int largoEtiquetaDecimas { get; set; } = 600;
        public bool papelContinuo { get; set; } = true;
        public bool talonTique { get; set; }
        public bool copiaTique { get; set; }
        public bool impresorActivo { get; set; } = true;
        public bool autodeteccionPapel { get; set; } = true;
        public int inicioPesable { get; set; } = 20;
        public bool pesoEnCodigo { get; set; }
        public int inicioNoPesable { get; set; } = 21;
        public bool unidadesEnCodigo { get; set; }
        public int formatoCodigo { get; set; } = 1;
        public bool codigoIndividualEnSuma { get; set; }
        public int brillo { get; set; } = 100;
        public int disenoVisor { get; set; } = 1;
        public bool beepTeclas { get; set; } = true;
        public bool vendedores36 { get; set; }
        public int? claveSuma { get; set; }
        public int? claveProgramacion { get; set; }
    }

    // Clave para entrar a la configuración de la balanza (clave de programación de la Kretz; de fábrica 99999)
    public class ClaveConfiguracionGuardar
    {
        public int? claveProgramacion { get; set; }
    }

    public class ConfiguracionBalanzaPedir
    {
        public string partes { get; set; } = "";  // H hora, B pitido, E empresa, T teclas, M publicidad, G general, K clave
        public List<int> sucursales { get; set; } = new();
        public List<int>? balanzas { get; set; }
    }
}
