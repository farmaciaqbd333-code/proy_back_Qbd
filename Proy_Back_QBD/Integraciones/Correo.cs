using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;

namespace Proy_back_QBD.Integraciones
{
    /// <summary>Correos con Resend (RESEND_API_KEY). El dominio de RESEND_FROM debe estar verificado en Resend.</summary>
    public class CorreoOptions
    {
        public string? ApiKey { get; set; }
        public string Remitente { get; set; } = "QBD Farmacia Magistral <no-responder@qbdfm.com>";
        /// <summary>Página web a la que llevan los enlaces (WEB_URL). Nunca se toma de la petición.</summary>
        public string Web { get; set; } = "https://qbdfm.com";
    }

    public interface ICorreo
    {
        bool EstaConfigurado { get; }
        string Web { get; }

        /// <summary>
        /// Envía en segundo plano: quien llama no sabe si salió ni cuánto tardó (así no se revela si una cuenta existe).
        /// Por cada <paramref name="clave"/>: uno cada 2 minutos y hasta 5 al día; devuelve false si se pasó de ese límite.
        /// </summary>
        bool Enviar(string clave, string para, string asunto, string html, string texto);
    }

    public sealed class CorreoResend : ICorreo
    {
        public const string Cliente = "resend";
        private const string Url = "https://api.resend.com/emails";
        private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(2);
        private const int MaximoDiario = 5;

        private readonly IHttpClientFactory _http;
        private readonly CorreoOptions _options;
        private readonly ILogger<CorreoResend> _logger;
        private readonly ConcurrentDictionary<string, (DateTime Inicio, DateTime Ultimo, int Cuenta)> _enviados = new();

        public CorreoResend(IHttpClientFactory http, IOptions<CorreoOptions> options, ILogger<CorreoResend> logger) =>
            (_http, _options, _logger) = (http, options.Value, logger);

        public bool EstaConfigurado => !string.IsNullOrWhiteSpace(_options.ApiKey);
        public string Web => _options.Web;

        public bool Enviar(string clave, string para, string asunto, string html, string texto)
        {
            if (!Permitir(clave, DateTime.UtcNow)) return false;
            _ = Task.Run(() => EnviarAsync(clave, para, asunto, html, texto));
            return true;
        }

        public bool Permitir(string clave, DateTime ahora)
        {
            var permitido = false;
            _enviados.AddOrUpdate(clave, _ => { permitido = true; return (ahora, ahora, 1); }, (_, p) =>
            {
                var nuevoDia = ahora - p.Inicio >= TimeSpan.FromDays(1);
                permitido = nuevoDia || (ahora - p.Ultimo >= Intervalo && p.Cuenta < MaximoDiario);
                return !permitido ? p : nuevoDia ? (ahora, ahora, 1) : (p.Inicio, ahora, p.Cuenta + 1);
            });
            return permitido;
        }

        /// <summary>No lanza: los fallos van al registro, sin el correo del destinatario ni el contenido.</summary>
        public async Task<bool> EnviarAsync(string clave, string para, string asunto, string html, string texto)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, Url)
                {
                    Content = JsonContent.Create(new { from = _options.Remitente, to = new[] { para }, subject = asunto, html, text = texto }),
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
                req.Headers.UserAgent.ParseAdd("qbd-backend/1.0"); // Resend lo exige
                using var res = await _http.CreateClient(Cliente).SendAsync(req);
                if (res.IsSuccessStatusCode) return true;
                _logger.LogError("Resend rechazó el correo {Clave}: {Codigo}. Revisa RESEND_API_KEY y que el dominio esté verificado.", clave, (int)res.StatusCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo enviar el correo {Clave}.", clave);
            }
            return false;
        }
    }
}
