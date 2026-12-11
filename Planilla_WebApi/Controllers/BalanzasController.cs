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
    }
}
