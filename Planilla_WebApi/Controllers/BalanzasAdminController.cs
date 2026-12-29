using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Planilla_WebApi.Conexiones;
using Planilla_WebApi.Modelos;
using Planilla_WebApi.Services;

namespace Planilla_WebApi.Controllers
{
    // Panel de administración de las balanzas de la franquicia (su base de balanzas en 192.168.1.11, ver
    // Scripts/Balanzas_Franquicia.sql). Lo ven los de nivel mayor a Reglas:Balanzas:NivelMinimo; un usuario de
    // franquicia ve sólo su sucursal. Mandar a las balanzas o configurarlas: sólo administradores
    // ([SoloAdministradoresBalanzas]: los que ven todas las sucursales). Productos y precios salen de dbDatos
    // (Programa1) y nadie los cambia desde acá.
    [Route("api/[controller]")]
    [ApiController]
    [SoloUsuariosBalanzas]
    [SinRestriccionSucursal]
    public class BalanzasAdminController : ControllerBase
    {
        private readonly string _conexion;

        public BalanzasAdminController(IConfiguration configuration)
        {
            _conexion = configuration.GetConnectionString("DefaultConnection") ?? "";
        }

        string Usuario => User.FindFirstValue(ClaimTypes.Name) ?? "?";

        ActionResult Leer(Func<dbBalanzasAdmin, object> leer)
        {
            try
            {
                return Ok(leer(new dbBalanzasAdmin(_conexion)));
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return StatusCode(StatusCodes.Status502BadGateway, "No se pudo leer la base de las balanzas. " + ex.Message);
            }
        }

        ActionResult Guardar(string procedimiento, params (string, object?)[] parametros)
        {
            try
            {
                var (problema, id) = new dbBalanzasAdmin(_conexion).Guardar(procedimiento, parametros);
                return problema == null ? Ok(new { id }) : BadRequest(problema);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return StatusCode(StatusCodes.Status502BadGateway, "No se pudo guardar en la base de las balanzas. " + ex.Message);
            }
        }

        static string Lista(IEnumerable<int> ids) => string.Join(",", ids.Where(i => i > 0).Distinct());

        // null = ve todas; si no, la única sucursal que puede ver
        int? Propia => SoloUsuariosBalanzasAttribute.EsAdministrador(HttpContext) ? null : RestriccionSucursal.SucursalPermitida(HttpContext);

        // GET api/BalanzasAdmin/Sucursales — sucursales (mismo número que en dbDatos) y sus balanzas
        [HttpGet("Sucursales")]
        public ActionResult GetSucursales() => Leer(db =>
        {
            var r = db.Ejecutar("spWebSucursales");
            var sucursales = r[0];
            var balanzas = r.Count > 1 ? r[1] : new();
            var propia = Propia;
            if (propia != null)
            {
                bool deLaPropia(Dictionary<string, object?> f) => RestriccionSucursal.MismaSucursal(Convert.ToInt32(f["idSucursal"]), propia.Value);
                sucursales = sucursales.Where(deLaPropia).ToList();
                balanzas = balanzas.Where(deLaPropia).ToList();
            }
            return new { sucursales, balanzas, administrador = propia == null };
        });

        // PUT api/BalanzasAdmin/Balanza — IP, puerto, nombre, leer ventas y activa de una balanza que ya existe
        [HttpPut("Balanza")]
        [SoloAdministradoresBalanzas]
        public ActionResult PutBalanza([FromBody] BalanzaEditar b) => Guardar("spWebGuardarBalanza",
            ("IdBalanza", b.idBalanza), ("Ip", b.ip), ("Puerto", b.puerto), ("Nombre", b.nombre), ("LeerVentas", b.leerVentas),
            ("Activa", b.activa), ("Usuario", Usuario));

        // Productos y rubros salen de dbDatos (Programa1): se copian antes de leerlos (ver SincronizarProductos)
        [HttpGet("Rubros")]
        public ActionResult GetRubros() => Leer(db => { db.SincronizarProductos(); return db.Ejecutar("spWebRubros")[0]; });

        // GET api/BalanzasAdmin/Productos — { productos, aviso }; ?actualizar=true copia ya desde dbDatos
        [HttpGet("Productos")]
        public ActionResult GetProductos(bool actualizar = false) => Leer(db =>
        {
            var aviso = db.SincronizarProductos(actualizar);
            return new { productos = db.Ejecutar("spWebProductos")[0], aviso };
        });

        // GET api/BalanzasAdmin/Precios?idSucursal=1 — precios vigentes hoy en esa sucursal
        [HttpGet("Precios")]
        public ActionResult GetPrecios(int idSucursal)
        {
            var propia = Propia;
            if (propia != null && !RestriccionSucursal.MismaSucursal(idSucursal, propia.Value))
            {
                return StatusCode(StatusCodes.Status403Forbidden, "Sólo podés ver los precios de tu sucursal.");
            }
            return Leer(db =>
            {
                db.SincronizarProductos();
                db.SincronizarPrecios(new[] { idSucursal });
                return db.Ejecutar("spWebPrecios", ("IdSucursal", idSucursal))[0];
            });
        }

        // POST api/BalanzasAdmin/Envio — pedir un envío: P precios vigentes (productos o todos) o S sincronizar
        [HttpPost("Envio")]
        [SoloAdministradoresBalanzas]
        public ActionResult PostEnvio([FromBody] EnvioBalanzaPedir e)
        {
            var lista = dbBalanzasAdmin.ListaValida(e.lista);
            if (lista == null)
            {
                return BadRequest("Lista de precios desconocida: tiene que ser F (franquicia) o V (venta).");
            }
            // Que vaya con productos y precios de dbDatos al día, de la lista elegida
            try
            {
                var db = new dbBalanzasAdmin(_conexion);
                db.SincronizarProductos(true);
                db.SincronizarPrecios(e.sucursales, true, lista);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return StatusCode(StatusCodes.Status502BadGateway, "No se pudieron traer productos y precios de dbDatos: no se mandó nada. " + ex.Message);
            }

            string descripcion = e.tipo == "S"
                ? (e.sobrantesEnCero ? "Sincronizar desde Sistema-Web (sin borrar)" : "Sincronizar desde Sistema-Web")
                : "Precios desde Sistema-Web" + (e.productos == null ? " (todos)" : $" ({e.productos.Count} productos)");
            descripcion += lista == "V" ? " · precios de venta" : " · precios de franquicia";
            return Guardar("spWebPedirEnvio", ("Tipo", e.tipo), ("Sucursales", Lista(e.sucursales)),
                ("Productos", e.productos == null ? null : Lista(e.productos)), ("SobrantesEnCero", e.sobrantesEnCero),
                ("Usuario", Usuario), ("Descripcion", descripcion));
        }

        // GET api/BalanzasAdmin/Envios — últimos envíos y pedidos hechos desde Sistema-Web
        [HttpGet("Envios")]
        [SoloAdministradoresBalanzas]
        public ActionResult GetEnvios() => Leer(db =>
        {
            var r = db.Ejecutar("spWebEnvios", ("Cantidad", 30));
            return new { envios = r[0], pedidos = r.Count > 1 ? r[1] : new() };
        });

        // GET api/BalanzasAdmin/Envios/12 — cómo va cada balanza de un envío
        [HttpGet("Envios/{idEnvio:int}")]
        [SoloAdministradoresBalanzas]
        public ActionResult GetEnvio(int idEnvio) => Leer(db => db.Ejecutar("spWebEnvioEquipos", ("IdEnvio", idEnvio))[0]);

        // POST api/BalanzasAdmin/Envios/12/Reintentar?idBalanza=3 (sin idBalanza = todas las que fallaron)
        [HttpPost("Envios/{idEnvio:int}/Reintentar")]
        [SoloAdministradoresBalanzas]
        public ActionResult PostReintentar(int idEnvio, int? idBalanza) =>
            Guardar("spWebReintentarEnvio", ("IdEnvio", idEnvio), ("IdBalanza", idBalanza));

        // ---------- Configuración (sólo administradores) ----------

        // GET api/BalanzasAdmin/Configuracion — teclas, publicidad, tiempos, configuración general, empresa por sucursal y PLU
        [HttpGet("Configuracion")]
        [SoloAdministradoresBalanzas]
        public ActionResult GetConfiguracion() => Leer(db =>
        {
            db.SincronizarProductos();
            var r = db.Ejecutar("spWebConfiguracion");
            var opciones = r.Count > 2 ? r[2].FirstOrDefault() : null;
            return new
            {
                teclas = r[0],
                mensajes = r.Count > 1 ? r[1] : new(),
                tiempos = opciones?.GetValueOrDefault("tiempos"),
                teclasBorradas = opciones?.GetValueOrDefault("teclasBorradas"),
                publicidadBorrada = opciones?.GetValueOrDefault("publicidadBorrada"),
                opcionesGenerales = opciones?.GetValueOrDefault("opcionesGenerales"),
                empresas = r.Count > 3 ? r[3] : new(),
                plus = r.Count > 4 ? r[4] : new(),
            };
        });

        [HttpPut("Configuracion/Tecla")]
        [SoloAdministradoresBalanzas]
        public ActionResult PutTecla([FromBody] TeclaBalanzaGuardar t) => Guardar("spWebGuardarTecla",
            ("Tecla", t.tecla), ("Nivel", t.nivel), ("Entidad", t.entidad), ("Codigo1", t.codigo1), ("Codigo2", t.codigo2));

        [HttpDelete("Configuracion/Tecla")]
        [SoloAdministradoresBalanzas]
        public ActionResult DeleteTecla(string tecla, int nivel) => Guardar("spWebBorrarTecla", ("Tecla", tecla), ("Nivel", nivel));

        [HttpPut("Configuracion/Mensaje")]
        [SoloAdministradoresBalanzas]
        public ActionResult PutMensaje([FromBody] MensajeBalanzaGuardar m) => Guardar("spWebGuardarMensaje",
            ("Codigo", m.codigo), ("Texto", m.texto), ("Efecto", 1), ("Imagen", 0), ("Sonido", 0));

        [HttpDelete("Configuracion/Mensaje/{codigo:int}")]
        [SoloAdministradoresBalanzas]
        public ActionResult DeleteMensaje(int codigo) => Guardar("spWebBorrarMensaje", ("Codigo", codigo));

        [HttpPut("Configuracion/Tiempos")]
        [SoloAdministradoresBalanzas]
        public ActionResult PutTiempos([FromBody] TiemposPublicidadGuardar t) => Guardar("spWebGuardarTiemposPublicidad",
            ("Espera", t.espera), ("Duracion", t.duracion), ("PantallaCompleta", t.pantallaCompleta));

        [HttpPut("Configuracion/Empresa")]
        [SoloAdministradoresBalanzas]
        public ActionResult PutEmpresa([FromBody] EmpresaBalanzaGuardar e) => Guardar("spWebGuardarEmpresa",
            ("IdSucursal", e.idSucursal), ("Codigo", e.codigo), ("Nombre", e.nombre), ("Direccion", e.direccion));

        [HttpPut("Configuracion/Opciones")]
        [SoloAdministradoresBalanzas]
        public ActionResult PutOpciones([FromBody] OpcionesBalanzaGuardar o) => Guardar("spWebGuardarOpcionesBalanza",
            ("NivelImpresion", o.nivelImpresion), ("LargoEtiquetaDecimas", o.largoEtiquetaDecimas), ("PapelContinuo", o.papelContinuo),
            ("TalonTique", o.talonTique), ("CopiaTique", o.copiaTique), ("ImpresorActivo", o.impresorActivo),
            ("AutodeteccionPapel", o.autodeteccionPapel), ("InicioPesable", o.inicioPesable), ("PesoEnCodigo", o.pesoEnCodigo),
            ("InicioNoPesable", o.inicioNoPesable), ("UnidadesEnCodigo", o.unidadesEnCodigo), ("FormatoCodigo", o.formatoCodigo),
            ("CodigoIndividualEnSuma", o.codigoIndividualEnSuma), ("Brillo", o.brillo), ("DisenoVisor", o.disenoVisor),
            ("BeepTeclas", o.beepTeclas), ("Vendedores36", o.vendedores36), ("ClaveSuma", o.claveSuma),
            ("ClaveProgramacion", o.claveProgramacion));

        // PUT api/BalanzasAdmin/Configuracion/Clave — cambia sólo la clave para entrar a la configuración de la balanza
        [HttpPut("Configuracion/Clave")]
        [SoloAdministradoresBalanzas]
        public ActionResult PutClave([FromBody] ClaveConfiguracionGuardar c) => Guardar("spWebGuardarClaveProgramacion",
            ("ClaveProgramacion", c.claveProgramacion));

        static readonly Dictionary<char, string> NombresPartes = new()
        {
            ['H'] = "hora", ['B'] = "prueba", ['E'] = "empresa", ['T'] = "teclas", ['M'] = "publicidad", ['G'] = "configuración general",
            ['K'] = "clave de configuración",
        };

        // POST api/BalanzasAdmin/Configuracion/Envio — mandar a las balanzas las partes elegidas (ninguna borra ventas)
        [HttpPost("Configuracion/Envio")]
        [SoloAdministradoresBalanzas]
        public ActionResult PostConfiguracionEnvio([FromBody] ConfiguracionBalanzaPedir c)
        {
            var partes = new string((c.partes ?? "").ToUpperInvariant().Where(NombresPartes.ContainsKey).Distinct().ToArray());
            var descripcion = "Configuración desde Sistema-Web: " + string.Join(", ", partes.Select(p => NombresPartes[p]));
            return Guardar("spWebPedirConfiguracion", ("Partes", partes), ("Sucursales", Lista(c.sucursales)),
                ("Balanzas", c.balanzas == null || c.balanzas.Count == 0 ? null : Lista(c.balanzas)),
                ("Usuario", Usuario), ("Descripcion", descripcion));
        }
    }
}
