using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Proy_back_QBD.Services.AppMedico
{
    /// <summary>Reglas pequeñas y puras de la app de médicos (fáciles de probar).</summary>
    public static class AppMedicoReglas
    {
        public const int MinContrasena = 6;
        public const int MaxContrasena = 72; // límite de BCrypt
        public const int MaxIntentos = 5;
        public static readonly TimeSpan Bloqueo = TimeSpan.FromMinutes(15);
        public const int MaxItemsPorPedido = 60;
        public const int MaxCantidad = 999;

        /// <summary>
        /// CMP normalizado: sin espacios, en mayúsculas y sin ceros a la izquierda
        /// ("091379" y "91379" son el mismo médico). Vacío si no hay CMP.
        /// </summary>
        public static string NormalizarCmp(string? cmp)
        {
            if (string.IsNullOrWhiteSpace(cmp)) return "";
            var limpio = new string(cmp.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            var sinCeros = limpio.TrimStart('0');
            return sinCeros.Length == 0 ? limpio : sinCeros;
        }

        public static string? ValidarContrasena(string? contrasena)
        {
            var c = contrasena?.Trim() ?? "";
            if (c.Length < MinContrasena) return $"La contraseña debe tener al menos {MinContrasena} caracteres.";
            if (c.Length > MaxContrasena) return $"La contraseña no puede tener más de {MaxContrasena} caracteres.";
            return null;
        }

        public static string Hashear(string contrasena) => BCrypt.Net.BCrypt.HashPassword(contrasena.Trim(), workFactor: 11);

        /// <summary>Solo acepta hash BCrypt (a diferencia de los usuarios, aquí nunca hubo texto plano).</summary>
        public static bool Verificar(string? contrasena, string? hash)
        {
            if (string.IsNullOrEmpty(contrasena) || string.IsNullOrEmpty(hash) || !hash.StartsWith("$2")) return false;
            try { return BCrypt.Net.BCrypt.Verify(contrasena.Trim(), hash); }
            catch { return false; }
        }

        /// <summary>Contraseña temporal de 8 caracteres sin letras confusas (0/O, 1/l/I).</summary>
        public static string GenerarTemporal()
        {
            const string alfabeto = "ABCDEFGHJKMNPQRSTUVWXYZabcdefghjkmnpqrstuvwxyz23456789";
            var sb = new StringBuilder(8);
            for (int i = 0; i < 8; i++) sb.Append(alfabeto[RandomNumberGenerator.GetInt32(alfabeto.Length)]);
            return sb.ToString();
        }

        private static readonly Regex DocumentoPaciente = new("^[0-9A-Za-z]{8,12}$", RegexOptions.Compiled);

        /// <summary>DNI (8 dígitos) o carné de extranjería / pasaporte (hasta 12).</summary>
        public static bool DocumentoValido(string? doc) => DocumentoPaciente.IsMatch(doc ?? "");

        // ===================== Búsqueda de pacientes =====================

        public const int MinBusquedaPaciente = 3;
        public const int MaxPacientes = 15;

        public static bool DniValido(string? dni) => dni is { Length: 8 } && dni.All(char.IsAsciiDigit);

        /// <summary>"12345678" → "•••••678": alcanza para distinguir homónimos sin mostrar el documento.</summary>
        public static string? OcultarDocumento(string? documento)
        {
            var d = Limpiar(documento);
            if (d == null) return null;
            return d.Length <= 3 ? new string('•', d.Length) : new string('•', d.Length - 3) + d[^3..];
        }

        /// <summary>Nombre completo en la respuesta de PeruDevs (estado, mensaje, resultado). null si no encontró a la persona.</summary>
        public static string? NombreDeReniec(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Object
                    || !doc.RootElement.TryGetProperty("estado", out var estado) || estado.ValueKind != JsonValueKind.True
                    || !doc.RootElement.TryGetProperty("resultado", out var r) || r.ValueKind != JsonValueKind.Object) return null;
                string? Texto(string campo) =>
                    r.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? Limpiar(v.GetString()) : null;
                if (Texto("nombres") == null) return Texto("nombre_completo");
                return string.Join(" ", new[] { Texto("nombres"), Texto("apellido_paterno"), Texto("apellido_materno") }.Where(t => t != null));
            }
            catch (JsonException) { return null; }
        }

        // ===================== Perfil del médico =====================

        public const int MaxTelefono = 20;
        public const int MaxCorreo = 120;
        public const int MaxConsultorio = 160;
        public const int MaxPresentacion = 280;
        public const int MaxBytesFoto = 3 * 1024 * 1024; // la app la envía reducida (~100-200 KB)

        private static readonly Regex Telefono = new(@"^\+?[0-9][0-9 ()\-]*$", RegexOptions.Compiled);
        private static readonly Regex Correo = new(@"^[^@\s<>,;]+@[^@\s<>,;]+\.[^@\s<>,;.]{2,}$", RegexOptions.Compiled);

        /// <summary>Sin espacios alrededor; null si queda vacío.</summary>
        public static string? Limpiar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        public static bool TelefonoValido(string telefono) =>
            telefono.Length <= MaxTelefono && Telefono.IsMatch(telefono) && telefono.Count(char.IsAsciiDigit) is >= 6 and <= 15;

        public static bool CorreoValido(string correo) => correo.Length <= MaxCorreo && Correo.IsMatch(correo);

        /// <summary>Bytes de un base64 (con o sin el prefijo "data:image/...;base64,"). null si no es válido.</summary>
        public static byte[]? LeerBase64(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            if (texto.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) texto = texto[(texto.IndexOf(',') + 1)..];
            try { return Convert.FromBase64String(texto); }
            catch (FormatException) { return null; }
        }

        /// <summary>
        /// Tipo real de la imagen según sus primeros bytes (no se confía en el nombre ni en el Content-Type enviados).
        /// null si no es JPG, PNG o WEBP.
        /// </summary>
        public static (string Extension, string ContentType)? TipoDeFoto(ReadOnlySpan<byte> b)
        {
            if (b.Length < 12) return null;
            if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return (".jpg", "image/jpeg");
            if (b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return (".png", "image/png");
            if (b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return (".webp", "image/webp");
            return null;
        }

        /// <summary>Mayúsculas y sin tildes.</summary>
        public static string SinTildes(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return "";
            var normal = texto.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normal.Length);
            foreach (var ch in normal)
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        // Especialidad del directorio de médicos → códigos de especialidad de la Lista de Precios
        private static readonly (string Clave, string[] Codigos)[] Mapa =
        {
            ("DERMOEST", new[] { "DERM", "COSM" }),
            ("DERMATO", new[] { "DERM" }),
            ("COSMET", new[] { "COSM" }),
            ("ESTETIC", new[] { "COSM" }),
            ("GINECO", new[] { "GO" }),
            ("OBSTETR", new[] { "GO" }),
            ("PEDIATR", new[] { "PED" }),
            ("GERIATR", new[] { "GER" }),
            ("OTORRINO", new[] { "ORL" }),
            ("TRAUMATO", new[] { "TRAU" }),
            ("REUMATO", new[] { "REUM" }),
            ("OFTALMO", new[] { "OFT" }),
            ("UROLOG", new[] { "URO" }),
            ("GASTRO", new[] { "GAST" }),
            ("ENDOCRINO", new[] { "ENDO" }),
            ("NEUMO", new[] { "NEUM" }),
        };

        /// <summary>
        /// Códigos de especialidad de la Lista de Precios que corresponden a la especialidad del médico.
        /// Solo devuelve códigos que existen en la lista (<paramref name="codigosLista"/>). Si no hay
        /// correspondencia (p. ej. MEDICINA INTERNA, MED. CIRUJANO) devuelve vacío: el médico ve todo.
        /// </summary>
        public static List<string> EspecialidadesSugeridas(string? especialidadMedico, IEnumerable<string> codigosLista)
        {
            var esp = SinTildes(especialidadMedico);
            if (esp.Length == 0) return new();
            var lista = codigosLista.Where(c => !string.IsNullOrWhiteSpace(c))
                .ToDictionary(c => SinTildes(c), c => c, StringComparer.Ordinal);

            var resultado = new List<string>();
            void Agregar(string codigo)
            {
                if (lista.TryGetValue(SinTildes(codigo), out var real) && !resultado.Contains(real)) resultado.Add(real);
            }

            foreach (var (clave, codigos) in Mapa)
                if (esp.Contains(clave)) foreach (var c in codigos) Agregar(c);

            // Regla general: un código de 3+ letras con el que empieza alguna palabra de la especialidad
            // (GER → GERIATRIA, PED → PEDIATRIA...).
            var palabras = Regex.Split(esp, "[^A-Z]+").Where(p => p.Length > 0).ToArray();
            foreach (var (normal, real) in lista)
                if (normal.Length >= 3 && palabras.Any(p => p.StartsWith(normal, StringComparison.Ordinal))) Agregar(real);

            return resultado;
        }
    }
}
