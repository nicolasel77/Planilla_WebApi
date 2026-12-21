using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Planilla_WebApi.Conexiones;
using Planilla_WebApi.Modelos;
using Planilla_WebApi.Services;
using Microsoft.AspNetCore.Authorization;
using System.Text.RegularExpressions;


namespace Planilla_WebApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AnalisisController : Controller
    {
        dbAnalisis db = new dbAnalisis();

        //// hhtpget para obtener las sucursales
        //[HttpGet]
        //public IList<Ventas> GetVentasAnuales(int tipo = 0, bool mostrarSucs = false)
        //{
        //    var ventas = db.VentaAnuales(tipo, mostrarSucs)?.ToList();
        //    // Retornar la lista de sucursales
        //    return ventas ?? new List<Ventas>();
        //}

        [HttpGet]
        public IList<Analisis> GetAnalisis(DateTime fecha, int suc = 0)
        {
            var analisis = db.Analisis(fecha, suc)?.ToList();

            return analisis ?? new List<Analisis>();
        }

        // Mapa de calor de ventas: venta semanal de todas las sucursales propias.
        // Solo oficina (los usuarios de sucursal y franquicia no ven las demás sucursales).
        // GET: api/Analisis/MapaCalor?desde=2025-12-22&hasta=2026-12-14
        [HttpGet("MapaCalor"), Authorize]
        public ActionResult<IList<MapaCalor>> GetMapaCalor(DateTime desde, DateTime hasta)
        {
            if (RestriccionSucursal.SucursalPermitida(HttpContext) != null)
            {
                return StatusCode(StatusCodes.Status403Forbidden, RestriccionSucursal.Mensaje);
            }

            if (hasta < desde)
            {
                return BadRequest("La fecha hasta es anterior a desde.");
            }

            // Límite configurable en appsettings.json: Reglas:Analisis:MapaCalorSemanasMaximas
            int maximo = Configuracion.Reglas.Analisis.MapaCalorSemanasMaximas;
            if ((hasta - desde).TotalDays > maximo * 7)
            {
                desde = hasta.AddDays(-maximo * 7);
            }

            try
            {
                return Ok(db.MapaCalor(desde, hasta));
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error en MapaCalor: " + ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, "No se pudieron leer las ventas.");
            }
        }

        // Ubicación de las sucursales propias para el mapa de ventas. Solo oficina, como MapaCalor.
        // GET: api/Analisis/Ubicaciones
        [HttpGet("Ubicaciones"), Authorize]
        public ActionResult<IList<UbicacionSucursal>> GetUbicaciones()
        {
            if (RestriccionSucursal.SucursalPermitida(HttpContext) != null)
            {
                return StatusCode(StatusCodes.Status403Forbidden, RestriccionSucursal.Mensaje);
            }

            try
            {
                var lista = db.Ubicaciones();
                if (lista == null)
                {
                    return StatusCode(StatusCodes.Status501NotImplemented, "Falta correr Scripts/Sucursales_Ubicacion.sql en dbDatos.");
                }
                return Ok(lista);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error en Ubicaciones: " + ex.Message);
                return StatusCode(StatusCodes.Status500InternalServerError, "No se pudieron leer las ubicaciones.");
            }
        }

    }
}
