using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Planilla_WebApi.Conexiones;
using Planilla_WebApi.Modelos;
using Planilla_WebApi.Services;

namespace Planilla_WebApi.Controllers
{
    // Ventas de las balanzas de la franquicia (su propia base de balanzas en 192.168.1.11).
    // Las ve Sistema-Web › Franquicia › Ventas de balanzas. Pide token (política por defecto de la API) y
    // RestriccionSucursalFilter no deja que un usuario de sucursal o franquicia pida otra sucursal ni "todas" (0).
    // Solo para nivel mayor a Reglas:Balanzas:NivelMinimo (o Reglas:Balanzas:Usuarios), salvo Permiso.
    [Route("api/[controller]")]
    [ApiController]
    [SoloUsuariosBalanzas]
    public class BalanzasController : ControllerBase
    {
        private readonly string _conexion;

        public BalanzasController(IConfiguration configuration)
        {
            _conexion = configuration.GetConnectionString("DefaultConnection") ?? "";
        }

        // GET api/Balanzas/Permiso — si el usuario ve lo de balanzas (la web muestra u oculta el menú)
        [HttpGet("Permiso")]
        [SoloUsuariosBalanzas(Ignorar = true)]
        public ActionResult GetPermiso() => Ok(new
        {
            permitido = SoloUsuariosBalanzasAttribute.Permitido(HttpContext),
            administrador = SoloUsuariosBalanzasAttribute.EsAdministrador(HttpContext)
        });

        // GET api/Balanzas/Resumen?sucursal=25&desde=2026-11-30&hasta=2026-12-06   (sucursal 0 = todas)
        [HttpGet("Resumen")]
        public ActionResult<Balanzas_Resumen> GetResumen(int sucursal, DateTime desde, DateTime hasta)
        {
            if (desde == default || hasta == default || hasta < desde)
            {
                return BadRequest("Revisá las fechas");
            }
            if ((hasta - desde).TotalDays > 366)
            {
                return BadRequest("Elegí un período de un año como máximo");
            }
            int desplazamiento = Configuracion.Reglas.Sucursales.DesplazamientoFranquicia;
            if (sucursal > desplazamiento) { sucursal -= desplazamiento; }

            try
            {
                return Ok(new dbBalanzas(_conexion).Resumen(desde, hasta, sucursal));
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudieron leer las ventas de balanzas");
            }
        }

        // GET api/Balanzas/Sucursales — sucursales que tienen balanzas (a franquicia/sucursal, solo la propia)
        [HttpGet("Sucursales")]
        public ActionResult<IList<Balanzas_Sucursal>> GetSucursales()
        {
            try
            {
                var lista = new dbBalanzas(_conexion).Sucursales();
                var propia = RestriccionSucursal.SucursalPermitida(HttpContext);
                if (propia != null)
                {
                    lista = lista.Where(s => RestriccionSucursal.MismaSucursal(s.id, propia.Value)).ToList();
                }
                return Ok(lista);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudieron leer las sucursales con balanzas");
            }
        }

        // ---- Leer ventas (Balanza26 Oficina/sql/040_lectura_web.sql) ----
        // Deja un pedido en dbo.PedidosLectura y el lector de balanzas lo atiende a los pocos segundos. Leer guarda las
        // ventas en la base y recién después las borra de la balanza (y pone en cero el total del visor): la web avisa y
        // pide confirmación. Cada sucursal pide la suya (RestriccionSucursalFilter); los administradores, cualquiera.

        string Usuario => User.FindFirstValue(ClaimTypes.Name) ?? "?";

        int Sucursal(int sucursal)
        {
            int desplazamiento = Configuracion.Reglas.Sucursales.DesplazamientoFranquicia;
            return sucursal > desplazamiento ? sucursal - desplazamiento : sucursal;
        }

        // POST api/Balanzas/Lectura?sucursal=1
        [HttpPost("Lectura")]
        public ActionResult PostLectura(int sucursal)
        {
            sucursal = Sucursal(sucursal);
            if (sucursal <= 0)
            {
                return BadRequest("Elegí la sucursal");
            }
            try
            {
                var (problema, id) = new dbBalanzasAdmin(_conexion).Guardar("spWebPedirLectura", ("IdSucursal", sucursal), ("Usuario", Usuario));
                if (problema != null)
                {
                    return BadRequest(problema);
                }
                return Ok(new { id });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudo pedir la lectura");
            }
        }

        // GET api/Balanzas/Lectura/15 — cómo va: estado P esperando, L leyendo, O listo, X alguna balanza no se pudo leer
        [HttpGet("Lectura/{id:int}")]
        public ActionResult GetLectura(int id)
        {
            try
            {
                var fila = new dbBalanzasAdmin(_conexion).Ejecutar("spWebEstadoLectura", ("IdPedido", id)).FirstOrDefault()?.FirstOrDefault();
                if (fila == null || !RestriccionSucursal.PuedeUsar(HttpContext, Convert.ToInt32(fila["idSucursal"])))
                {
                    return NotFound("No existe esa lectura");
                }
                return Ok(fila);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudo ver la lectura");
            }
        }

        // GET api/Balanzas/Lecturas?sucursal=1 — últimas lecturas (sucursal 0 = todas, solo si ve todas)
        [HttpGet("Lecturas")]
        public ActionResult GetLecturas(int sucursal)
        {
            sucursal = Sucursal(sucursal);
            try
            {
                var lista = new dbBalanzasAdmin(_conexion).Ejecutar("spWebLecturas", ("IdSucursal", sucursal > 0 ? sucursal : null), ("Cantidad", 20)).FirstOrDefault() ?? new();
                return Ok(lista);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudieron leer las lecturas");
            }
        }

        // ---- Ventas sin PLU o sin pesar (Balanza26 Oficina/sql/046_ventas_sin_plu_web.sql) ----
        // Las carga la sucursal desde la pantalla principal de Sistema-Web, sólo si tiene balanzas. Las puede usar
        // cualquier usuario (también las sucursales, nivel 1 y 2): RestriccionSucursalFilter no deja tocar otra sucursal.
        // Se guardan como ventas a mano sin PLU del día de hoy; borrar sólo toca ésas, nunca las leídas de las balanzas.

        // GET api/Balanzas/SinPlu?sucursal=1 — si la sucursal tiene balanzas, total de hoy y cada carga
        [HttpGet("SinPlu")]
        [SoloUsuariosBalanzas(Ignorar = true)]
        public ActionResult GetSinPlu(int sucursal)
        {
            sucursal = Sucursal(sucursal);
            if (sucursal <= 0)
            {
                return BadRequest("Elegí la sucursal");
            }
            try
            {
                var r = new dbBalanzasAdmin(_conexion).Ejecutar("spWebVentasSinPlu", ("IdSucursal", sucursal), ("Fecha", null));
                var estado = r.FirstOrDefault()?.FirstOrDefault();
                return Ok(new
                {
                    tieneBalanzas = estado != null && Convert.ToBoolean(estado["tieneBalanzas"]),
                    fecha = estado?["fecha"],
                    total = estado?["total"] ?? 0m,
                    ventas = r.Count > 1 ? r[1] : new()
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudieron leer las ventas sin PLU");
            }
        }

        // POST api/Balanzas/SinPlu  { sucursal, importe }
        [HttpPost("SinPlu")]
        [SoloUsuariosBalanzas(Ignorar = true)]
        public ActionResult PostSinPlu([FromBody] Balanzas_VentaSinPlu venta)
        {
            int sucursal = Sucursal(venta.sucursal);
            if (sucursal <= 0)
            {
                return BadRequest("Elegí la sucursal");
            }
            if (venta.importe <= 0)
            {
                return BadRequest("Escribí un importe mayor a cero");
            }
            try
            {
                var (problema, id) = new dbBalanzasAdmin(_conexion).Guardar("spWebGuardarVentaSinPlu",
                    ("IdSucursal", sucursal), ("Importe", Math.Round(venta.importe, 2)), ("Usuario", Usuario));
                if (problema != null)
                {
                    return BadRequest(problema);
                }
                return Ok(new { id });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudo guardar la venta sin PLU");
            }
        }

        // DELETE api/Balanzas/SinPlu/15?sucursal=1 — sólo una carga de hoy de esa sucursal
        [HttpDelete("SinPlu/{id:long}")]
        [SoloUsuariosBalanzas(Ignorar = true)]
        public ActionResult DeleteSinPlu(long id, int sucursal)
        {
            sucursal = Sucursal(sucursal);
            if (sucursal <= 0)
            {
                return BadRequest("Elegí la sucursal");
            }
            try
            {
                var (problema, _) = new dbBalanzasAdmin(_conexion).Guardar("spWebBorrarVentaSinPlu", ("IdVenta", id), ("IdSucursal", sucursal));
                if (problema != null)
                {
                    return BadRequest(problema);
                }
                return Ok();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
                return BadRequest("No se pudo borrar la venta sin PLU");
            }
        }
    }
}
