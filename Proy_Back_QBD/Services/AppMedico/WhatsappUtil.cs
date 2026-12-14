namespace Proy_back_QBD.Services.AppMedico
{
    public static class WhatsappUtil
    {
        /// <summary>
        /// Celular peruano para wa.me: "952 202 143" o "+51 952202143" → "51952202143".
        /// Devuelve null si no es un celular (fijo, "000-000-000", "string", vacío...).
        /// </summary>
        public static string? Normalizar(string? telefono)
        {
            var n = new string((telefono ?? "").Where(char.IsAsciiDigit).ToArray());
            if (n.StartsWith("0051")) n = n[4..];
            else if (n.Length == 11 && n.StartsWith("51")) n = n[2..];
            return n.Length == 9 && n[0] == '9' ? "51" + n : null;
        }
    }
}
