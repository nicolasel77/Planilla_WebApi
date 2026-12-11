using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Planilla_WebApi.Services
{
    /// <summary>
    /// Todo lo de balanzas (ventas y panel de administración) es solo para los usuarios de
    /// Reglas:Balanzas:Usuarios en appsettings.json (administrador / sistemas). Al resto le da 403.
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
            return !string.IsNullOrEmpty(nombre) &&
                   (Configuracion.Reglas.Balanzas.Usuarios ?? Array.Empty<string>())
                       .Any(u => string.Equals(u, nombre, StringComparison.OrdinalIgnoreCase));
        }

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
