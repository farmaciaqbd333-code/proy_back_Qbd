using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Proy_back_QBD.Services.Clinica
{
    /// <summary>
    /// Códigos de 6 dígitos para confirmar que un correo existe y es de quien lo escribe. Van en memoria:
    /// si el servidor se reinicia, se pide otro. Cada código vale para un documento y un correo.
    /// </summary>
    public class CodigosCorreo
    {
        public static readonly TimeSpan Duracion = TimeSpan.FromMinutes(15);
        public const int MaxIntentos = 5;
        /// <summary>Códigos al día por documento, a cualquier correo: evita usar la web para enviar correos a desconocidos.</summary>
        public const int MaxPorDocumento = 8;

        private sealed class Codigo { public string Valor = ""; public DateTime Vence; public int Intentos; }
        private readonly ConcurrentDictionary<string, Codigo> _codigos = new();

        private static string Clave(string documento, string correo) => $"{documento}|{correo}";

        public static string Generar() => RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");

        private readonly ConcurrentDictionary<string, (DateTime Inicio, int Cuenta)> _pedidos = new();

        public bool PuedePedir(string documento, DateTime ahora)
        {
            foreach (var (doc, p) in _pedidos) if (ahora - p.Inicio >= TimeSpan.FromDays(1)) _pedidos.TryRemove(doc, out _);
            return !_pedidos.TryGetValue(documento, out var x) || x.Cuenta < MaxPorDocumento;
        }

        public void Guardar(string documento, string correo, string codigo, DateTime ahora)
        {
            foreach (var (clave, c) in _codigos) if (c.Vence <= ahora) _codigos.TryRemove(clave, out _);
            _pedidos.AddOrUpdate(documento, _ => (ahora, 1), (_, p) => (p.Inicio, p.Cuenta + 1));
            _codigos[Clave(documento, correo)] = new Codigo { Valor = codigo, Vence = ahora + Duracion };
        }

        public bool HayVigente(string documento, string correo, DateTime ahora) =>
            _codigos.TryGetValue(Clave(documento, correo), out var c) && c.Vence > ahora && c.Intentos < MaxIntentos;

        /// <summary>El código sirve una sola vez y se anula tras varios intentos fallidos.</summary>
        public bool Usar(string documento, string correo, string? codigo, DateTime ahora)
        {
            if (!_codigos.TryGetValue(Clave(documento, correo), out var c)) return false;
            lock (c)
            {
                if (c.Vence <= ahora || ++c.Intentos > MaxIntentos || c.Valor != codigo?.Trim()) return false;
                c.Vence = DateTime.MinValue;
                return true;
            }
        }
    }
}
