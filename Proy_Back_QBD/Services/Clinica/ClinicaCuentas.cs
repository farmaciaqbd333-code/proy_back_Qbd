using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Security;
using Proy_back_QBD.Services.AppMedico;

namespace Proy_back_QBD.Services.Clinica
{
    /// <summary>Cuentas de pacientes y asistentes: registro, ingreso, contraseña y sesión.</summary>
    public class ClinicaCuentas : ClinicaBase
    {
        private const string Incorrecto = "Documento o contraseña incorrectos.";
        private readonly string _secreto;

        public ClinicaCuentas(ApiContext db, IOptions<JwtOptions> jwt) : base(db) => _secreto = jwt.Value.Secret;

        // ===================== Sesiones =====================

        private static T Vigente<T>(T? cuenta, int version) where T : CuentaClinica =>
            cuenta is { Activo: true } && cuenta.VersionToken == version
                ? cuenta : throw new NoAutorizadoException("Tu sesión ya no es válida. Vuelve a iniciar sesión.");

        public async Task<ClinicaPaciente> SesionPaciente(int id, int version) =>
            Vigente(await Db.ClinicaPacientes.FirstOrDefaultAsync(p => p.Id == id), version);

        /// <summary>El asistente pierde el acceso si su médico lo pierde.</summary>
        public async Task<ClinicaAsistente> SesionAsistente(int id, int version)
        {
            var a = Vigente(await Db.ClinicaAsistentes.FirstOrDefaultAsync(x => x.Id == id), version);
            if (!await MedicoHabilitado(a.Cmp)) throw new NoAutorizadoException("El acceso de tu médico está desactivado. Comunícate con QBD.");
            return a;
        }

        public async Task<Profesional> SesionMedico(int accesoId, int version)
        {
            var acceso = await Db.MedicoAccesos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accesoId);
            if (acceso is not { Activo: true } || acceso.VersionToken != version || await Medico(acceso.Cmp) == null)
                throw new NoAutorizadoException("Tu sesión ya no es válida. Vuelve a iniciar sesión.");
            return new Profesional(acceso.Cmp, false, acceso.Id);
        }

        // ===================== Ingreso =====================

        private async Task Validar(CuentaClinica? cuenta, string? contrasena)
        {
            if (cuenta == null) throw new NoAutorizadoException(Incorrecto);
            var ahora = Ahora();
            if (cuenta.BloqueadoHasta > ahora) throw new NoAutorizadoException("Demasiados intentos fallidos. Intenta de nuevo en unos minutos.");
            if (!AppMedicoReglas.Verificar(contrasena, cuenta.ContrasenaHash))
            {
                if (++cuenta.IntentosFallidos >= AppMedicoReglas.MaxIntentos)
                {
                    cuenta.BloqueadoHasta = ahora.Add(AppMedicoReglas.Bloqueo);
                    cuenta.IntentosFallidos = 0;
                }
                await Db.SaveChangesAsync();
                throw new NoAutorizadoException(Incorrecto);
            }
            if (!cuenta.Activo) throw new NoAutorizadoException("Tu acceso está desactivado. Comunícate con QBD.");
            cuenta.IntentosFallidos = 0;
            cuenta.BloqueadoHasta = null;
            cuenta.UltimoIngreso = ahora;
            await Db.SaveChangesAsync();
        }

        public async Task<ClinicaSesionRes> LoginPaciente(ClinicaLoginReq req)
        {
            var doc = Documento(req.Documento);
            var p = await Db.ClinicaPacientes.FirstOrDefaultAsync(x => x.Documento == doc);
            await Validar(p, req.Contrasena);
            return Sesion(p!);
        }

        public async Task<ClinicaSesionRes> LoginAsistente(ClinicaLoginReq req)
        {
            var doc = Documento(req.Documento);
            var a = await Db.ClinicaAsistentes.FirstOrDefaultAsync(x => x.Documento == doc);
            await Validar(a, req.Contrasena);
            await SesionAsistente(a!.Id, a.VersionToken);
            return await Sesion(a);
        }

        private ClinicaSesionRes Sesion(ClinicaPaciente p)
        {
            var (token, expira) = ClinicaTokens.Generar(ClinicaTokens.TipoPaciente, p.Id, p.VersionToken, _secreto);
            return new ClinicaSesionRes { Token = token, Expira = expira, Paciente = Perfil(p) };
        }

        private async Task<ClinicaSesionRes> Sesion(ClinicaAsistente a)
        {
            var (token, expira) = ClinicaTokens.Generar(ClinicaTokens.TipoAsistente, a.Id, a.VersionToken, _secreto);
            return new ClinicaSesionRes { Token = token, Expira = expira, Asistente = await Perfil(a) };
        }

        public static PacientePerfilRes Perfil(ClinicaPaciente p) => new()
        {
            Id = p.Id, Documento = p.Documento, Nombre = p.Nombre, FechaNacimiento = p.FechaNacimiento, Telefono = p.Telefono,
            Correo = p.Correo, Verificado = p.Verificado, DebeCambiarContrasena = p.DebeCambiar,
        };

        public async Task<AsistentePerfilRes> Perfil(ClinicaAsistente a) => new()
        {
            Id = a.Id, Documento = a.Documento, Nombre = a.Nombre, Telefono = a.Telefono, DebeCambiarContrasena = a.DebeCambiar,
            Activo = a.Activo, UltimoIngreso = a.UltimoIngreso, Cmp = a.Cmp, Medico = await NombreMedico(a.Cmp),
        };

        // ===================== Contraseña =====================

        private async Task CambiarClave(CuentaClinica c, ClinicaClaveReq req)
        {
            if (!AppMedicoReglas.Verificar(req.Actual, c.ContrasenaHash)) throw new BadRequestException("La contraseña actual no es correcta.");
            if (AppMedicoReglas.ValidarContrasena(req.Nueva) is { } error) throw new BadRequestException(error);
            if (req.Nueva!.Trim() == req.Actual!.Trim()) throw new BadRequestException("La contraseña nueva debe ser distinta de la actual.");
            c.ContrasenaHash = AppMedicoReglas.Hashear(req.Nueva);
            c.DebeCambiar = false;
            c.VersionToken++;
            await Db.SaveChangesAsync();
        }

        public async Task<ClinicaSesionRes> CambiarClavePaciente(ClinicaPaciente p, ClinicaClaveReq req) { await CambiarClave(p, req); return Sesion(p); }
        public async Task<ClinicaSesionRes> CambiarClaveAsistente(ClinicaAsistente a, ClinicaClaveReq req) { await CambiarClave(a, req); return await Sesion(a); }

        private async Task<ClaveTemporalRes> Temporal(CuentaClinica c)
        {
            var temporal = AppMedicoReglas.GenerarTemporal();
            c.ContrasenaHash = AppMedicoReglas.Hashear(temporal);
            c.DebeCambiar = true;
            c.IntentosFallidos = 0;
            c.BloqueadoHasta = null;
            c.VersionToken++;
            await Db.SaveChangesAsync();
            return new ClaveTemporalRes { Id = c.Id, ContrasenaTemporal = temporal };
        }

        // ===================== Paciente =====================

        public async Task<ClinicaSesionRes> Registrar(PacienteRegistroReq req)
        {
            var doc = Documento(req.Documento);
            var nombre = Texto(req.Nombre, 200, "Nombre") ?? throw new BadRequestException("Escribe tu nombre completo.");
            var telefono = TelefonoOpcional(req.Telefono) ?? throw new BadRequestException("Escribe tu celular: lo usamos para confirmar tus citas.");
            var correo = CorreoOpcional(req.Correo);
            if (AppMedicoReglas.ValidarContrasena(req.Contrasena) is { } error) throw new BadRequestException(error);
            if (req.FechaNacimiento is { } f && (f > Hoy() || f.Year < 1900)) throw new BadRequestException("Revisa tu fecha de nacimiento.");
            if (!req.Acepta) throw new BadRequestException("Para registrarte debes aceptar el uso de tus datos.");

            var p = await Db.ClinicaPacientes.FirstOrDefaultAsync(x => x.Documento == doc);
            if (p?.ContrasenaHash != null)
                throw new BadRequestException("Ese documento ya tiene una cuenta. Ingresa con tu contraseña o pide a QBD que la restablezca.");
            if (p == null)
            {
                p = new ClinicaPaciente { Documento = doc, Nombre = nombre.ToUpperInvariant(), FechaCreacion = Ahora() };
                Db.ClinicaPacientes.Add(p);
            }
            // Si el consultorio ya lo había registrado se conserva su nombre, y hay que volver a mostrar el documento
            p.Verificado = false;
            p.FechaNacimiento = req.FechaNacimiento;
            p.Telefono = telefono;
            p.Correo = correo;
            p.ContrasenaHash = AppMedicoReglas.Hashear(req.Contrasena!);
            p.DebeCambiar = false;
            p.FechaConsentimiento = Ahora();
            p.UltimoIngreso = Ahora();
            await Db.SaveChangesAsync();
            return Sesion(p);
        }

        private static string? CorreoOpcional(string? valor)
        {
            var c = AppMedicoReglas.Limpiar(valor)?.ToLowerInvariant();
            if (c != null && !AppMedicoReglas.CorreoValido(c)) throw new BadRequestException("El correo no es válido.");
            return c;
        }

        public async Task<PacientePerfilRes> EditarPaciente(ClinicaPaciente p, PacienteEditarReq req)
        {
            p.Telefono = TelefonoOpcional(req.Telefono) ?? throw new BadRequestException("El celular no puede quedar vacío.");
            p.Correo = CorreoOpcional(req.Correo);
            await Db.SaveChangesAsync();
            return Perfil(p);
        }

        /// <summary>Confirma que se vio el documento del paciente: desde ahí ve su historia en la web.</summary>
        public async Task<PacienteClinicaRes> Verificar(int id, string? cmp, bool valor = true)
        {
            var p = cmp != null ? await PacienteDe(cmp, id) : await PacientePorId(id);
            if (valor && p.ContrasenaHash == null) throw new BadRequestException("El paciente aún no creó su cuenta en la web.");
            p.Verificado = valor;
            await Db.SaveChangesAsync();
            return APaciente(p);
        }

        private async Task<ClinicaPaciente> PacientePorId(int id) =>
            await Db.ClinicaPacientes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new NotFoundException("No se encontró el paciente.");

        public async Task<ClaveTemporalRes> RestablecerPaciente(int id)
        {
            var p = await PacientePorId(id);
            if (p.ContrasenaHash == null) throw new BadRequestException("El paciente aún no creó su cuenta en la web: debe registrarse él mismo y aceptar el uso de sus datos.");
            // QBD la entrega viendo el documento, pero la verificación se marca aparte y a propósito
            p.Verificado = false;
            return await Temporal(p);
        }

        public async Task<PacienteClinicaRes> ActivarPaciente(int id, bool valor)
        {
            var p = await PacientePorId(id);
            p.Activo = valor;
            p.VersionToken++;
            await Db.SaveChangesAsync();
            return APaciente(p);
        }

        public async Task<List<PacienteClinicaRes>> Pacientes(string? texto, string? cmp)
        {
            var q = cmp != null ? PacientesDe(cmp) : Db.ClinicaPacientes;
            foreach (var palabra in (texto ?? "").Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))
                q = q.Where(p => p.Nombre.ToUpper().Contains(palabra) || p.Documento.StartsWith(palabra));
            var lista = (await q.AsNoTracking().OrderBy(p => p.Nombre).ThenBy(p => p.Id).Take(200).ToListAsync()).Select(APaciente).ToList();
            var ids = lista.Select(p => p.Id).ToList();
            var ultimas = await Db.ClinicaCitas.AsNoTracking()
                .Where(c => ids.Contains(c.PacienteId) && c.Estado != EstadosCita.Cancelada && (cmp == null || c.Cmp == cmp))
                .GroupBy(c => c.PacienteId).Select(g => new { g.Key, Fecha = g.Max(c => c.Fecha) }).ToDictionaryAsync(x => x.Key, x => x.Fecha);
            foreach (var p in lista) if (ultimas.TryGetValue(p.Id, out var f)) p.UltimaCita = f;
            return lista;
        }

        // ===================== Asistentes =====================

        public async Task<List<AsistentePerfilRes>> Asistentes(string cmp)
        {
            var res = new List<AsistentePerfilRes>();
            foreach (var a in await Db.ClinicaAsistentes.AsNoTracking().Where(a => a.Cmp == cmp).OrderBy(a => a.Nombre).ToListAsync())
                res.Add(await Perfil(a));
            return res;
        }

        public async Task<ClaveTemporalRes> CrearAsistente(string cmp, AsistenteCrearReq req)
        {
            if (!await MedicoHabilitado(cmp)) throw new BadRequestException("El médico no tiene acceso activo al portal.");
            var doc = Documento(req.Documento);
            var nombre = Texto(req.Nombre, 200, "Nombre") ?? throw new BadRequestException("Escribe el nombre del asistente.");
            if (await Db.ClinicaAsistentes.AnyAsync(a => a.Documento == doc))
                throw new BadRequestException("Ese documento ya tiene una cuenta de asistente. Comunícate con QBD.");
            var a = new ClinicaAsistente { Cmp = cmp, Documento = doc, Nombre = nombre.ToUpperInvariant(), Telefono = TelefonoOpcional(req.Telefono), FechaCreacion = Ahora() };
            Db.ClinicaAsistentes.Add(a);
            return await Temporal(a);
        }

        private async Task<ClinicaAsistente> AsistenteDe(string cmp, int id) =>
            await Db.ClinicaAsistentes.FirstOrDefaultAsync(a => a.Id == id && a.Cmp == cmp) ?? throw new NotFoundException("No se encontró el asistente.");

        public async Task<ClaveTemporalRes> RestablecerAsistente(string cmp, int id) => await Temporal(await AsistenteDe(cmp, id));

        public async Task<AsistentePerfilRes> ActivarAsistente(string cmp, int id, bool valor)
        {
            var a = await AsistenteDe(cmp, id);
            a.Activo = valor;
            a.VersionToken++;
            await Db.SaveChangesAsync();
            return await Perfil(a);
        }
    }
}
