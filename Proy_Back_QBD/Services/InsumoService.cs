using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Dto.Insumo;
using Proy_back_QBD.Models;


namespace Proy_back_QBD.Services
{
    public class InsumoService : IInsumoService
    {
        private readonly ApiContext _context;
        private readonly IMapper _mapper;
        public InsumoService(ApiContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }

        public async Task<Insumo?> Actualizar(int id, InsumoUpdateReq request)
        {
            Insumo? insumo = await _context.Insumos.FindAsync(id);
            if (insumo == null)
            {
                return null;
            }
            int? currentFamiliaId = insumo.IdFamilia;
            _mapper.Map(request, insumo);
            if (request.FamiliaId <= 0)
            {
                if (currentFamiliaId.HasValue && currentFamiliaId.Value > 0)
                {
                    insumo.IdFamilia = currentFamiliaId;
                }
                else if (insumo.Clasificacion == "PI" || insumo.Tipo?.StartsWith("PI") == true)
                {
                    var piFam = await _context.Familias.FirstOrDefaultAsync(f => f.Abreviatura == "PI");
                    insumo.IdFamilia = piFam?.Id ?? 8;
                }
                else
                {
                    var mpFam = await _context.Familias.FirstOrDefaultAsync(f => f.Abreviatura == "MP");
                    insumo.IdFamilia = mpFam?.Id ?? 1;
                }
            }
            GuardarEspecificaciones(insumo, request.Especificaciones);
            await _context.SaveChangesAsync();
            return insumo;
        }

        public async Task<Insumo?> ActualizarPdf(int id, string pdfUrl)
        {
            Insumo? insumo = await _context.Insumos.FindAsync(id);
            if (insumo == null)
            {
                return null;
            }
            insumo.Pdf = pdfUrl;
            await _context.SaveChangesAsync();
            return insumo;
        }

        public async Task<Insumo?> Crear(InsumoCreateReq request)
        {
            Insumo? insumo = _mapper.Map<Insumo>(request);
            insumo.ModificadorId = insumo.CreadorId;
            if (request.FamiliaId <= 0)
            {
                if (insumo.Clasificacion == "PI" || insumo.Tipo?.StartsWith("PI") == true)
                {
                    var piFam = await _context.Familias.FirstOrDefaultAsync(f => f.Abreviatura == "PI");
                    insumo.IdFamilia = piFam?.Id ?? 8;
                }
                else
                {
                    var mpFam = await _context.Familias.FirstOrDefaultAsync(f => f.Abreviatura == "MP");
                    insumo.IdFamilia = mpFam?.Id ?? 1;
                }
            }
            GuardarEspecificaciones(insumo, request.Especificaciones);
            _context.Insumos.Add(insumo);
            await _context.SaveChangesAsync();
            return insumo;
        }

        private static bool EsPi(Insumo i) =>
            string.Equals(i.Clasificacion, "PI", StringComparison.OrdinalIgnoreCase) || (i.Tipo?.StartsWith("PI", StringComparison.OrdinalIgnoreCase) ?? false);

        /// <summary>
        /// Guarda las especificaciones solo si el insumo es PI. null = no tocar lo guardado;
        /// todo vacío = borrar. Si llegan para un insumo que no es PI, se borran.
        /// </summary>
        public static void GuardarEspecificaciones(Insumo insumo, EspecificacionesPi? esp)
        {
            if (esp == null) return;
            bool vacio = string.IsNullOrWhiteSpace(esp.Descripcion) && string.IsNullOrWhiteSpace(esp.Desintegracion)
                && esp.PesoPromedio == null && esp.Tolerancia == null && esp.PesoCapsulaVacia == null;
            if (!EsPi(insumo) || vacio) esp = new EspecificacionesPi();
            insumo.EspecDescripcion = Texto(esp.Descripcion);
            insumo.EspecUnidad = Texto(esp.Unidad);
            insumo.EspecPesoPromedio = esp.PesoPromedio;
            insumo.EspecTolerancia = esp.Tolerancia;
            insumo.EspecPesoCapsulaVacia = esp.PesoCapsulaVacia;
            insumo.EspecDesintegracion = Texto(esp.Desintegracion);
        }

        private static string? Texto(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

        public async Task<Insumo?> Eliminar(int id)
        {
            Insumo? insumo = await _context.Insumos.FindAsync(id);
            if (insumo == null)
            {
                return null;
            }

            _context.Remove(insumo);
            await _context.SaveChangesAsync();
            return insumo;
        }

        public async Task<List<InsumoLabRes>?> ListaFormulaR(int FormulaRId)
        {
            List<InsumoLabRes> response = await _context.InsumosR
                                                        .Where(w => w.FormulaRId == FormulaRId)
                                                        .OrderBy(obd => obd.FechaCreacion)
                                                        .Select(s => new InsumoLabRes
                                                        {
                                                            Id = s.InsumoId,
                                                            Descripcion = s.Insumo.Descripcion,
                                                            FactorCorreccion = s.Insumo.FactorCorreccion,
                                                            Dilucion = s.Insumo.Dilucion,
                                                            UnidadMedida = s.Insumo.UnidadMedida
                                                        })
                                                        .ToListAsync();
            return response;
        }
        public async Task<List<InsumoLabRes>?> ListaInsLab(int FormulaRId)
        {
            List<InsumoLabRes> response = await _context.InsumosR
                                                        .Where(w => w.FormulaRId == FormulaRId)
                                                        .OrderBy(obd => obd.FechaCreacion)
                                                        .Select(s => new InsumoLabRes
                                                        {
                                                            Id = s.InsumoId,
                                                            Descripcion = s.Insumo.Descripcion,
                                                            FactorCorreccion = s.Insumo.FactorCorreccion,
                                                            Dilucion = s.Insumo.Dilucion,
                                                            UnidadMedida = s.Insumo.UnidadMedida
                                                        })
                                                        .ToListAsync();
            return response;
        }

        public async Task<List<InsumoFindAllRes?>> Obtener()
        {
            List<InsumoFindAllRes> response = await _context.Insumos
                                            .OrderBy(obd => obd.FechaCreacion)
                                            .Select(s => new InsumoFindAllRes
                                            {
                                                Id = s.Id,
                                                Descripcion = s.Descripcion,
                                                FactorCorreccion = s.FactorCorreccion,
                                                Dilucion = s.Dilucion ?? "",
                                                UnidadMedida = s.UnidadMedida,
                                                Costo = s.Costo ?? 0,
                                                Familia = s.Familia != null ? s.Familia.Abreviatura : "",
                                                FormaFarmaceutica = s.FormaFarmaceutica ?? "",
                                                NumeroCas = s.NumeroCas,
                                                Base = s.Base,
                                                UsoMin = s.UsoMin,
                                                Sal = s.Sal,
                                                UsoMax = s.UsoMax,
                                                FactorE = s.FactorE,
                                                PrecioCosto = s.PrecioCosto,
                                                PrecioVenta = s.PrecioVenta,
                                                Higroscopico = s.Higroscopico,
                                                Fotosensible = s.Fotosensible,
                                                Refrigerado = s.Refrigerado,
                                                Pdf = s.Pdf,
                                                Densidad = s.Densidad,
                                                Clasificacion = s.Clasificacion,
                                                Tipo = s.Tipo,
                                                Especificaciones = s.EspecDescripcion != null || s.EspecPesoPromedio != null || s.EspecTolerancia != null
                                                    || s.EspecPesoCapsulaVacia != null || s.EspecDesintegracion != null
                                                    ? new EspecificacionesPi
                                                    {
                                                        Descripcion = s.EspecDescripcion,
                                                        Unidad = s.EspecUnidad,
                                                        PesoPromedio = s.EspecPesoPromedio,
                                                        Tolerancia = s.EspecTolerancia,
                                                        PesoCapsulaVacia = s.EspecPesoCapsulaVacia,
                                                        Desintegracion = s.EspecDesintegracion,
                                                    }
                                                    : null
                                            })
                                            .ToListAsync();
            if (response == null)
            {
                return null;
            }
            return response;
        }

        public async Task<InsumoFindIdRes?> ObtenerById(int id)
        {
            InsumoFindIdRes? response = await _context.Insumos
                                            .OrderBy(obd => obd.FechaCreacion)
                                            .Select(s => new InsumoFindIdRes
                                            {
                                                Id = s.Id,
                                                Descripcion = s.Descripcion,
                                                UnidadMedida = s.UnidadMedida,
                                                FactorCorreccion = s.FactorCorreccion,
                                                Dilucion = s.Dilucion ?? "",
                                                Costo = s.Costo ?? 0,
                                                Familia = s.Familia != null ? s.Familia.Abreviatura : "",
                                                FormaFarmaceutica = s.FormaFarmaceutica ?? "",
                                                NumeroCas = s.NumeroCas,
                                                Base = s.Base,
                                                UsoMin = s.UsoMin,
                                                Sal = s.Sal,
                                                UsoMax = s.UsoMax,
                                                FactorE = s.FactorE,
                                                PrecioCosto = s.PrecioCosto,
                                                PrecioVenta = s.PrecioVenta,
                                                Higroscopico = s.Higroscopico,
                                                Fotosensible = s.Fotosensible,
                                                Refrigerado = s.Refrigerado,
                                                Pdf = s.Pdf,
                                                Densidad = s.Densidad,
                                                Especificaciones = s.EspecDescripcion != null || s.EspecPesoPromedio != null || s.EspecTolerancia != null
                                                    || s.EspecPesoCapsulaVacia != null || s.EspecDesintegracion != null
                                                    ? new EspecificacionesPi
                                                    {
                                                        Descripcion = s.EspecDescripcion,
                                                        Unidad = s.EspecUnidad,
                                                        PesoPromedio = s.EspecPesoPromedio,
                                                        Tolerancia = s.EspecTolerancia,
                                                        PesoCapsulaVacia = s.EspecPesoCapsulaVacia,
                                                        Desintegracion = s.EspecDesintegracion,
                                                    }
                                                    : null
                                            })
                                            .FirstOrDefaultAsync(s => s.Id == id);
            if (response == null)
            {
                return null;
            }
            return response;
        }
    }
}