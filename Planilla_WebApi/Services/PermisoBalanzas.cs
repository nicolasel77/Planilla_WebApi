using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Planilla_WebApi.Services
{
    /// <summary>
    /// Todo lo de balanzas (ventas y panel de administración) es solo para usuarios con nivel mayor a
    /// Reglas:Balanzas:NivelMinimo (2: sucursales y supervisores no) o que estén en Reglas:Balanzas:Usuarios.
    /// Al resto le da 403.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class SoloUsuariosBalanzasAttribute : Attribute, IAuthorizationFilter
    {
        /// <summary>En una acción: no controlar (por ejemplo, la que solo dice si el usuario tiene permiso).</summary>
        public bool Ignorar { get; set; }

        public const string Mensaje = "No tenés permiso para ver lo de balanzas.";

        public static bool Permitido(HttpContext http)
        {
            var nombre = http.User?.FindFirstValue(ClaimTypes.Name);
            if (string.IsNullOrEmpty(nombre))
            {
                return false;
            }
            var reglas = Configuracion.Reglas.Balanzas;
            if ((reglas.Usuarios ?? Array.Empty<string>()).Any(u => string.Equals(u, nombre, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            var nivel = RestriccionFecha.NivelUsuario(http);
            return nivel != null && nivel.Value > reglas.NivelMinimo;
        }

        /// <summary>
        /// Administrador de balanzas: además de tener permiso, ve todas las sucursales (no es un usuario de
        /// sucursal o franquicia restringido a la suya). Sólo ellos mandan cosas a las balanzas o las configuran.
        /// </summary>
        public static bool EsAdministrador(HttpContext http) =>
            Permitido(http) && RestriccionSucursal.SucursalPermitida(http) == null;

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            // El atributo de la acción manda sobre el del controlador
            var ultimo = context.ActionDescriptor.EndpointMetadata.OfType<SoloUsuariosBalanzasAttribute>().LastOrDefault();
            if (ultimo != null && ultimo.Ignorar)
            {
                return;
            }
            if (!Permitido(context.HttpContext))
            {
                context.Result = new ObjectResult(Mensaje) { StatusCode = StatusCodes.Status403Forbidden };
            }
        }
    }
}

namespace Planilla_WebApi.Services
{
    /// <summary>Sólo administradores de balanzas (ver SoloUsuariosBalanzasAttribute.EsAdministrador). Al resto, 403.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class SoloAdministradoresBalanzasAttribute : Attribute, IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context)
        {
            if (!SoloUsuariosBalanzasAttribute.EsAdministrador(context.HttpContext))
            {
                context.Result = new ObjectResult("Sólo un administrador puede mandar cosas a las balanzas o cambiarlas.")
                { StatusCode = StatusCodes.Status403Forbidden };
            }
        }
    }
}
