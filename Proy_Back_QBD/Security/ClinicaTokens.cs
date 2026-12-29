using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace Proy_back_QBD.Security
{
    /// <summary>
    /// Tokens del módulo Clínica para ASISTENTES y PACIENTES. Otra audiencia: no sirven en las rutas del
    /// personal ni en las de la app de médicos. El "sub" no es numérico (igual que <see cref="AppMedicoTokens"/>).
    /// </summary>
    public static class ClinicaTokens
    {
        public const string Esquema = "Clinica";
        public const string Audience = "qbd-clinica";
        /// <summary>Paciente con sesión.</summary>
        public const string PoliticaPaciente = "ClinicaPaciente";
        /// <summary>Médico (token de la app de médicos) o su asistente.</summary>
        public const string PoliticaProfesional = "ClinicaProfesional";

        public const string TipoPaciente = "paciente";
        public const string TipoAsistente = "asistente";
        public static readonly TimeSpan Duracion = TimeSpan.FromDays(7);

        public static (string Token, DateTime Expira) Generar(string tipo, int id, int version, string secreto)
        {
            var expira = DateTime.UtcNow.Add(Duracion);
            return (Crear(Audience, tipo, id, version, expira, secreto), expira);
        }

        private static string Crear(string audiencia, string tipo, int id, int version, DateTime expira, string secreto)
        {
            var token = new JwtSecurityToken(
                issuer: JwtTokens.Issuer,
                audience: audiencia,
                claims: new Claim[]
                {
                    new(JwtRegisteredClaimNames.Sub, $"{tipo}:{id}"),
                    new(AppMedicoTokens.ClaimTipo, tipo),
                    new(AppMedicoTokens.ClaimAcceso, id.ToString()),
                    new(AppMedicoTokens.ClaimVersion, version.ToString()),
                    new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                },
                notBefore: DateTime.UtcNow.AddSeconds(-5),
                expires: expira,
                signingCredentials: new SigningCredentials(JwtTokens.CrearClave(secreto), SecurityAlgorithms.HmacSha256));
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public static TokenValidationParameters Validacion(string secreto)
        {
            var p = AppMedicoTokens.Validacion(secreto);
            p.ValidAudience = Audience;
            p.NameClaimType = JwtRegisteredClaimNames.Sub;
            return p;
        }

        // Enlace para crear otra contraseña: otra audiencia, así no sirve como sesión. Lleva la versión de la cuenta,
        // que sube al cambiar la contraseña: el enlace sirve una sola vez.
        private const string AudienceClave = "qbd-clinica-clave";
        public static readonly TimeSpan DuracionEnlace = TimeSpan.FromMinutes(30);

        public static string GenerarEnlace(int id, int version, string secreto) => Crear(AudienceClave, TipoPaciente, id, version, DateTime.UtcNow.Add(DuracionEnlace), secreto);

        /// <summary>Paciente y versión del enlace; null si es falso o venció.</summary>
        public static (int Id, int Version)? LeerEnlace(string? token, string secreto)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length > 2000) return null;
            var p = Validacion(secreto);
            p.ValidAudience = AudienceClave;
            try
            {
                var user = new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(token, p, out _);
                return Id(user, TipoPaciente) is > 0 and var id ? (id, AppMedicoTokens.Version(user)) : null;
            }
            catch (Exception e) when (e is SecurityTokenException or ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Id de la cuenta si el token es de ese tipo; 0 si no.</summary>
        public static int Id(ClaimsPrincipal user, string tipo) =>
            user.FindFirst(AppMedicoTokens.ClaimTipo)?.Value == tipo
            && int.TryParse(user.FindFirst(AppMedicoTokens.ClaimAcceso)?.Value, out var id) ? id : 0;
    }
}
