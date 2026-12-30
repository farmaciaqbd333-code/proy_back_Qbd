namespace Proy_back_QBD.Security
{
    /// <summary>
    /// Tipos de usuario del sistema (columna usuarios.tipo_id).
    /// Usar estas constantes en lugar de números sueltos.
    /// </summary>
    public static class Roles
    {
        public const int Admin = 1;
        public const int DirectorTecnico = 2;
        public const int AsesorVentas = 3;
        public const int Formulador = 4;
        public const int Supervisor = 8;
        public const int S1 = 9;
        /// <summary>Asistente del Director Técnico: entra a los mismos módulos que él, sin gestionar usuarios.</summary>
        public const int AsistenteDT = 10;
        /// <summary>Solo entra al módulo Clínica (citas, cobros y caja), no a los demás.</summary>
        public const int AsistenteClinica = 11;

        /// <summary>
        /// Para [Authorize(Roles = ...)]: Admin, Supervisor y S1.
        /// (Debe ser una constante de texto; mantener en línea con <see cref="PuedeGestionarUsuarios"/>.)
        /// </summary>
        public const string GestionUsuarios = "1,8,9";

        /// <summary>Política del módulo Clínica: ver <see cref="PuedeEntrarClinica"/>.</summary>
        public const string PoliticaClinica = "ModuloClinica";

        /// <summary>Entran a Clínica <see cref="Admin"/>, <see cref="AsistenteClinica"/> y quien tenga marcada la casilla "Dar acceso a Clínica".</summary>
        public static bool PuedeEntrarClinica(System.Security.Claims.ClaimsPrincipal user) =>
            JwtTokens.Rol(user) is Admin or AsistenteClinica || user.HasClaim(JwtTokens.ClaimAccesoClinica, "1");

        /// <summary>Solo el administrador.</summary>
        public const string SoloAdmin = "1";

        public static bool PuedeGestionarUsuarios(int rol) => rol is Admin or Supervisor or S1;
    }
}
