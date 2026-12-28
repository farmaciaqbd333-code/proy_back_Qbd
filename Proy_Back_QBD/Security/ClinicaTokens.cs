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
            var token = new JwtSecurityToken(
                issuer: JwtTokens.Issuer,
                audience: Audience,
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
            return (new JwtSecurityTokenHandler().WriteToken(token), expira);
        }

        public static TokenValidationParameters Validacion(string secreto)
        {
            var p = AppMedicoTokens.Validacion(secreto);
            p.ValidAudience = Audience;
            p.NameClaimType = JwtRegisteredClaimNames.Sub;
            return p;
        }

        /// <summary>Id de la cuenta si el token es de ese tipo; 0 si no.</summary>
        public static int Id(ClaimsPrincipal user, string tipo) =>
            user.FindFirst(AppMedicoTokens.ClaimTipo)?.Value == tipo
            && int.TryParse(user.FindFirst(AppMedicoTokens.ClaimAcceso)?.Value, out var id) ? id : 0;
    }
}
