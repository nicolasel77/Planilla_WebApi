using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Planilla_WebApi.Conexiones;
using Planilla_WebApi.Modelos;
using Planilla_WebApi.Services;

namespace Planilla_WebApi.Controllers
{
    // Panel de administración de las balanzas de la franquicia (su base de balanzas en 192.168.1.11, ver
    // Scripts/Balanzas_Franquicia.sql). Solo para nivel mayor a Reglas:Balanzas:NivelMinimo, que
    // administran todas las sucursales: por eso no aplica la restricción por sucursal.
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

        // GET api/BalanzasAdmin/Sucursales — sucursales (mismo número que en dbDatos) y sus balanzas
        [HttpGet("Sucursales")]
        public ActionResult GetSucursales() => Leer(db =>
        {
            var r = db.Ejecutar("spWebSucursales");
            return new { sucursales = r[0], balanzas = r.Count > 1 ? r[1] : new() };
        });

        // PUT api/BalanzasAdmin/Balanza — IP, puerto, nombre, leer ventas y activa de una balanza que ya existe
        [HttpPut("Balanza")]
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
        public ActionResult GetPrecios(int idSucursal) => Leer(db => { db.SincronizarProductos(); return db.Ejecutar("spWebPrecios", ("IdSucursal", idSucursal))[0]; });

        // POST api/BalanzasAdmin/Precios — guarda con fecha de hoy en las sucursales elegidas; enviar = también a las balanzas
        [HttpPost("Precios")]
        public ActionResult PostPrecios([FromBody] PreciosBalanzaGuardar g)
        {
            if (g.precios.Count > 2000)
            {
                return BadRequest("Demasiados precios de una vez.");
            }
            var texto = string.Join(";", g.precios.Select(p => p.id + "=" + p.precio.ToString(CultureInfo.InvariantCulture)));
            return Guardar("spWebGuardarPrecios", ("Sucursales", Lista(g.sucursales)), ("Precios", texto), ("Enviar", g.enviar), ("Usuario", Usuario));
        }

        // POST api/BalanzasAdmin/Envio — pedir un envío: P precios vigentes (productos o todos) o S sincronizar
        [HttpPost("Envio")]
        public ActionResult PostEnvio([FromBody] EnvioBalanzaPedir e)
        {
            // Que vaya con los productos de dbDatos al día (si falla, se manda con lo que ya estaba copiado)
            try { new dbBalanzasAdmin(_conexion).SincronizarProductos(); }
            catch (Exception ex) { Console.WriteLine(ex.Message); }

            string descripcion = e.tipo == "S"
                ? (e.sobrantesEnCero ? "Sincronizar desde Sistema-Web (sin borrar)" : "Sincronizar desde Sistema-Web")
                : "Precios desde Sistema-Web" + (e.productos == null ? " (todos)" : $" ({e.productos.Count} productos)");
            return Guardar("spWebPedirEnvio", ("Tipo", e.tipo), ("Sucursales", Lista(e.sucursales)),
                ("Productos", e.productos == null ? null : Lista(e.productos)), ("SobrantesEnCero", e.sobrantesEnCero),
                ("Usuario", Usuario), ("Descripcion", descripcion));
        }

        // GET api/BalanzasAdmin/Envios — últimos envíos y pedidos hechos desde Sistema-Web
        [HttpGet("Envios")]
        public ActionResult GetEnvios() => Leer(db =>
        {
            var r = db.Ejecutar("spWebEnvios", ("Cantidad", 30));
            return new { envios = r[0], pedidos = r.Count > 1 ? r[1] : new() };
        });

        // GET api/BalanzasAdmin/Envios/12 — cómo va cada balanza de un envío
        [HttpGet("Envios/{idEnvio:int}")]
        public ActionResult GetEnvio(int idEnvio) => Leer(db => db.Ejecutar("spWebEnvioEquipos", ("IdEnvio", idEnvio))[0]);

        // POST api/BalanzasAdmin/Envios/12/Reintentar?idBalanza=3 (sin idBalanza = todas las que fallaron)
        [HttpPost("Envios/{idEnvio:int}/Reintentar")]
        public ActionResult PostReintentar(int idEnvio, int? idBalanza) =>
            Guardar("spWebReintentarEnvio", ("IdEnvio", idEnvio), ("IdBalanza", idBalanza));
    }
}
