using Microsoft.EntityFrameworkCore;
using proy_back_Qbd.Exceptions;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.AppMedico;
using Proy_back_QBD.Dto.Clinica;
using Proy_back_QBD.Models.AppMedico;
using Proy_back_QBD.Models.Clinica;
using Proy_back_QBD.Services.AppMedico;

namespace Proy_back_QBD.Services.Clinica
{
    /// <summary>
    /// Historia clínica y recetas. Cada médico ve SOLO lo que él escribió; el paciente ve todo lo suyo
    /// (menos las notas privadas) cuando su documento está verificado. El personal y los asistentes no tienen acceso.
    /// </summary>
    public class ClinicaHistorias : ClinicaBase
    {
        private const int MaxItems = 30;
        private readonly IAppMedicoService _medicos;

        public ClinicaHistorias(ApiContext db, IAppMedicoService medicos) : base(db) => _medicos = medicos;

        // ===================== Historia =====================

        public async Task<HistoriaRes> Historia(Profesional quien, int pacienteId)
        {
            SoloMedico(quien);
            return await Armar(await PacienteDe(quien.Cmp, pacienteId), quien.Cmp);
        }

        public async Task<HistoriaRes> HistoriaPropia(ClinicaPaciente p)
        {
            if (!p.Verificado) throw new BadRequestException("Para ver tu historia clínica muestra tu documento en tu próxima consulta o en una sede de QBD.");
            return await Armar(p, null);
        }

        private async Task<HistoriaRes> Armar(ClinicaPaciente p, string? cmp)
        {
            var limite = Ahora() - ClinicaReglas.EdicionAtencion;
            var atenciones = new List<AtencionRes>();
            foreach (var a in await Db.ClinicaAtenciones.AsNoTracking().Where(a => a.PacienteId == p.Id && (cmp == null || a.Cmp == cmp))
                         .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id).ToListAsync())
                atenciones.Add(new AtencionRes
                {
                    Id = a.Id, Fecha = a.Fecha, Medico = await NombreMedico(a.Cmp), Especialidad = (await Medico(a.Cmp))?.Especialidad,
                    Motivo = a.Motivo, Examen = a.Examen, Diagnostico = a.Diagnostico, Indicaciones = a.Indicaciones,
                    NotasPrivadas = cmp != null ? a.NotasPrivadas : null, Editable = cmp != null && a.Fecha > limite,
                });
            return new HistoriaRes
            {
                Paciente = APaciente(p), Alergias = p.Alergias, Antecedentes = p.Antecedentes, Atenciones = atenciones,
                Citas = await ACitas(Db.ClinicaCitas.Where(c => c.PacienteId == p.Id && (cmp == null || c.Cmp == cmp)).OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Hora).Take(100), paraPaciente: cmp == null),
                Recetas = await ARecetas(Db.ClinicaRecetas.Where(r => r.PacienteId == p.Id && (cmp == null || r.Cmp == cmp))),
            };
        }

        public async Task GuardarAntecedentes(Profesional quien, int pacienteId, AntecedentesReq req)
        {
            SoloMedico(quien);
            var p = await PacienteDe(quien.Cmp, pacienteId);
            p.Alergias = Texto(req.Alergias, 1000, "Alergias");
            p.Antecedentes = Texto(req.Antecedentes, 4000, "Antecedentes");
            await Db.SaveChangesAsync();
        }

        private static void Llenar(ClinicaAtencion a, AtencionReq req)
        {
            a.Motivo = Texto(req.Motivo, 2000, "Motivo") ?? throw new BadRequestException("Escribe el motivo de la consulta.");
            a.Diagnostico = Texto(req.Diagnostico, 2000, "Diagnóstico") ?? throw new BadRequestException("Escribe el diagnóstico.");
            a.Examen = Texto(req.Examen, 4000, "Examen");
            a.Indicaciones = Texto(req.Indicaciones, 4000, "Indicaciones");
            a.NotasPrivadas = Texto(req.NotasPrivadas, 4000, "Notas privadas");
            a.FechaModificacion = Ahora();
        }

        /// <summary>Registra la atención; si viene de una cita, la marca ATENDIDA.</summary>
        public async Task<int> Atender(Profesional quien, AtencionReq req)
        {
            SoloMedico(quien);
            var p = await PacienteDe(quien.Cmp, req.PacienteId);
            var a = new ClinicaAtencion { PacienteId = p.Id, Cmp = quien.Cmp, Fecha = Ahora() };
            Llenar(a, req);
            if (req.CitaId is { } citaId)
            {
                var cita = await Db.ClinicaCitas.FirstOrDefaultAsync(c => c.Id == citaId && c.Cmp == quien.Cmp && c.PacienteId == p.Id)
                    ?? throw new BadRequestException("La cita no corresponde a ese paciente.");
                if (cita.Fecha > Hoy()) throw new BadRequestException("La cita todavía no ha pasado.");
                ComprobarIngreso(cita);
                a.CitaId = cita.Id;
                if (EstadosCita.Abierta(cita.Estado)) { cita.Estado = EstadosCita.Atendida; cita.FechaModificacion = Ahora(); }
            }
            Db.ClinicaAtenciones.Add(a);
            await Db.SaveChangesAsync();
            return a.Id;
        }

        /// <summary>Se corrige dentro de las 24 horas; después la historia no se altera: se agrega otra atención.</summary>
        public async Task EditarAtencion(Profesional quien, int id, AtencionReq req)
        {
            SoloMedico(quien);
            var a = await Db.ClinicaAtenciones.FirstOrDefaultAsync(x => x.Id == id && x.Cmp == quien.Cmp) ?? throw new NotFoundException("No se encontró la atención.");
            if (a.Fecha <= Ahora() - ClinicaReglas.EdicionAtencion) throw new BadRequestException("Pasaron más de 24 horas: registra una atención nueva con la corrección.");
            Llenar(a, req);
            await Db.SaveChangesAsync();
        }

        // ===================== Recetas =====================

        private async Task<List<RecetaRes>> ARecetas(IQueryable<ClinicaReceta> q)
        {
            var recetas = await q.AsNoTracking().Include(r => r.Items).OrderByDescending(r => r.Fecha).ThenByDescending(r => r.Id).ToListAsync();
            var pedidos = recetas.Where(r => r.PedidoMedicoId != null).Select(r => r.PedidoMedicoId!.Value).ToList();
            var estados = await Db.PedidosMedico.AsNoTracking().Where(p => pedidos.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Estado);
            var ids = recetas.Select(r => r.PacienteId).Distinct().ToList();
            var pacientes = await Db.ClinicaPacientes.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            var res = new List<RecetaRes>();
            foreach (var r in recetas)
                res.Add(new RecetaRes
                {
                    Id = r.Id, Fecha = r.Fecha, Cmp = (await Medico(r.Cmp))?.Cmp?.Trim() ?? r.Cmp, Medico = await NombreMedico(r.Cmp), Especialidad = (await Medico(r.Cmp))?.Especialidad,
                    Paciente = pacientes[r.PacienteId].Nombre, Documento = pacientes[r.PacienteId].Documento,
                    Indicaciones = r.Indicaciones, Anulada = r.Anulada, PedidoMedicoId = r.PedidoMedicoId,
                    PedidoEstado = r.PedidoMedicoId is { } pid ? estados.GetValueOrDefault(pid) : null,
                    Items = r.Items.OrderBy(i => i.Id).Select(i => new RecetaItemDto
                    {
                        ProductoId = i.ListaPrecioId, Descripcion = i.Descripcion, Cantidad = i.Cantidad, FormaFarmaceutica = i.FormaFarmaceutica,
                        Contenido = i.Contenido, Um = i.Um, Diagnostico = i.Diagnostico, ZonaAplicacion = i.ZonaAplicacion, Indicaciones = i.Indicaciones,
                    }).ToList(),
                });
            return res;
        }

        public async Task<RecetaRes> Recetar(Profesional quien, SesionMedico sesion, RecetaReq req)
        {
            SoloMedico(quien);
            var p = await PacienteDe(quien.Cmp, req.PacienteId);
            var items = req.Items ?? new();
            if (items.Count == 0) throw new BadRequestException("Agrega al menos una fórmula o producto.");
            if (items.Count > MaxItems) throw new BadRequestException($"Una receta puede tener como máximo {MaxItems} fórmulas.");
            if (req.AtencionId is { } at && !await Db.ClinicaAtenciones.AnyAsync(a => a.Id == at && a.Cmp == quien.Cmp && a.PacienteId == p.Id))
                throw new BadRequestException("La atención no corresponde a ese paciente.");

            // Solo productos que QBD asignó al médico; el nombre sale de la base
            var ids = items.Where(i => i.ProductoId != null).Select(i => i.ProductoId!.Value).Distinct().ToList();
            var productos = ids.Count == 0 ? new Dictionary<int, string>() : await _medicos.ProductosPermitidos(sesion, ids);
            var receta = new ClinicaReceta
            {
                PacienteId = p.Id, Cmp = quien.Cmp, AtencionId = req.AtencionId, Fecha = Ahora(), Indicaciones = Texto(req.Indicaciones, 4000, "Indicaciones"),
            };
            foreach (var i in items)
            {
                if (i.Cantidad < 1 || i.Cantidad > AppMedicoReglas.MaxCantidad) throw new BadRequestException($"La cantidad debe estar entre 1 y {AppMedicoReglas.MaxCantidad}.");
                if (i.Contenido is <= 0 or > 100000) throw new BadRequestException("El contenido (g, ml o unidades) debe ser mayor que cero.");
                string descripcion;
                if (i.ProductoId is { } pid)
                    descripcion = productos.TryGetValue(pid, out var n) ? n : throw new BadRequestException("Un producto ya no está en tu lista. Actualiza y vuelve a elegirlo.");
                else
                    descripcion = Texto(i.Descripcion, 2000, "Fórmula") ?? throw new BadRequestException("Escribe la fórmula o elige un producto.");
                receta.Items.Add(new ClinicaRecetaItem
                {
                    ListaPrecioId = i.ProductoId, Descripcion = descripcion, Cantidad = i.Cantidad, Contenido = i.Contenido,
                    FormaFarmaceutica = Texto(i.FormaFarmaceutica, 60, "Forma farmacéutica"), Um = Texto(i.Um, 10, "U.M."),
                    Diagnostico = Texto(i.Diagnostico, 200, "Diagnóstico"), ZonaAplicacion = Texto(i.ZonaAplicacion, 200, "Zona de aplicación"),
                    Indicaciones = Texto(i.Indicaciones, 500, "Modo de uso"),
                });
            }
            Db.ClinicaRecetas.Add(receta);
            await Db.SaveChangesAsync();
            return (await ARecetas(Db.ClinicaRecetas.Where(r => r.Id == receta.Id))).Single();
        }

        private async Task<ClinicaReceta> RecetaDe(Profesional quien, int id)
        {
            SoloMedico(quien);
            return await Db.ClinicaRecetas.Include(r => r.Items).FirstOrDefaultAsync(r => r.Id == id && r.Cmp == quien.Cmp) ?? throw new NotFoundException("No se encontró la receta.");
        }

        private async Task<bool> PedidoVigente(ClinicaReceta r) =>
            r.PedidoMedicoId != null && await Db.PedidosMedico.AnyAsync(p => p.Id == r.PedidoMedicoId && p.Estado != EstadosPedidoMedico.Anulado);

        public async Task<RecetaRes> Anular(Profesional quien, int id)
        {
            var r = await RecetaDe(quien, id);
            if (await PedidoVigente(r)) throw new BadRequestException("La receta ya se envió a QBD. Anula primero ese pedido.");
            r.Anulada = true;
            await Db.SaveChangesAsync();
            return (await ARecetas(Db.ClinicaRecetas.Where(x => x.Id == id))).Single();
        }

        /// <summary>Envía la receta a QBD: crea el pedido que el personal atiende en "Pedidos de médicos".</summary>
        public async Task<RecetaRes> Enviar(Profesional quien, SesionMedico sesion, int id, int sedeId)
        {
            var r = await RecetaDe(quien, id);
            if (r.Anulada) throw new BadRequestException("La receta está anulada.");
            var p = await Db.ClinicaPacientes.AsNoTracking().FirstAsync(x => x.Id == r.PacienteId);
            return await CrearPedido(r, p, sesion, sedeId, delPaciente: false);
        }

        /// <summary>
        /// El propio paciente pide que QBD prepare su receta. Va por el mismo camino que el envío del médico, pero sin
        /// precios (la lista del médico no es la del paciente) y avisando al personal que coordine con el paciente.
        /// </summary>
        public async Task<RecetaRes> PedirPropia(ClinicaPaciente p, int id, int sedeId)
        {
            if (!p.Verificado) throw new BadRequestException("Para pedir tu receta primero muestra tu documento en tu consulta o en una sede de QBD.");
            var r = await Db.ClinicaRecetas.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id && x.PacienteId == p.Id)
                ?? throw new NotFoundException("No se encontró la receta.");
            if (r.Anulada) throw new BadRequestException("Tu médico anuló esa receta. Consulta con él.");
            var acceso = await Db.MedicoAccesos.AsNoTracking().FirstOrDefaultAsync(a => a.Cmp == r.Cmp && a.Activo);
            if (acceso == null || await Medico(r.Cmp) == null)
                throw new BadRequestException("No se puede pedir esta receta por la web. Escribe a QBD y te ayudamos.");
            return await CrearPedido(r, p, new SesionMedico(acceso.Id, acceso.VersionToken), sedeId, delPaciente: true);
        }

        private async Task<RecetaRes> CrearPedido(ClinicaReceta r, ClinicaPaciente p, SesionMedico sesion, int sedeId, bool delPaciente)
        {
            if (await PedidoVigente(r)) throw new BadRequestException("La receta ya se envió a QBD.");
            var aviso = delPaciente ? $"PEDIDO DEL PACIENTE por la web: coordinar precio y entrega con {p.Nombre}, cel. {p.Telefono}. " : "";
            var pedido = await _medicos.CrearPedido(sesion, new PedidoMedicoCreateReq
            {
                SedeId = sedeId, PacienteNombre = p.Nombre, PacienteDni = p.Documento,
                Observacion = Corta($"{aviso}Receta N° {r.Id}. {r.Indicaciones}".Trim(), 1000),
                Items = r.Items.OrderBy(i => i.Id).Select(i => new PedidoMedicoItemReq
                {
                    ProductoId = i.ListaPrecioId ?? 0, FormulaManual = delPaciente || i.ListaPrecioId == null ? i.Descripcion : null,
                    Cantidad = i.Cantidad, Observacion = Corta(Detalle(i), 500),
                }).ToList(),
            });
            r.PedidoMedicoId = pedido.Id;
            await Db.SaveChangesAsync();
            return (await ARecetas(Db.ClinicaRecetas.Where(x => x.Id == r.Id))).Single();
        }

        private static string Corta(string t, int n) => t.Length <= n ? t : t[..(n - 1)] + "…";

        private static string Detalle(ClinicaRecetaItem i) => string.Join(" · ", new[]
        {
            i.FormaFarmaceutica,
            i.Contenido is { } c ? $"{c.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} {i.Um}".Trim() : null,
            i.Diagnostico != null ? $"Dx: {i.Diagnostico}" : null,
            i.ZonaAplicacion != null ? $"Zona: {i.ZonaAplicacion}" : null,
            i.Indicaciones,
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }
}
