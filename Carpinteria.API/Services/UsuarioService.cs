using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Usuario.Input;
using TP5_Servicios_API_REST.DTOs.Usuario.Output;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class UsuarioService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public UsuarioService(
            AppDbContext context,
            BitacoraService bitacoraService,
            NotificacionService notificacionService,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _bitacoraService = bitacoraService;
            _notificacionService = notificacionService;
            _httpContextAccessor = httpContextAccessor;
        }

        private int ObtenerUsuarioIdActual()
        {
            var userIdClaim = _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)
                              ?? _httpContextAccessor.HttpContext?.User?.FindFirst("id");

            if (userIdClaim != null && int.TryParse(userIdClaim.Value, out int usuarioId))
            {
                return usuarioId;
            }

            throw new UnauthorizedAccessException("No se pudo obtener el ID del usuario desde el token JWT.");
        }

        private async Task<string> ObtenerNombreRolAsync(int rolesId)
        {
            return await _context.Roles
                .AsNoTracking()
                .Where(r => r.RolesId == rolesId)
                .Select(r => r.NombreRoles)
                .FirstOrDefaultAsync() ?? $"Rol #{rolesId}";
        }

        public async Task<List<UsuarioDtoOutput>> ObtenerlosATodos(int page = 1, int pageSize = 10)
        {
            try
            {
                return await _context.Usuarios
                    .Include(u => u.Roles)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(u => new UsuarioDtoOutput(
                        u.UsuarioId,
                        u.Nombre,
                        u.Apellido,
                        u.Email,
                        u.Roles != null ? u.Roles.NombreRoles : "Sin rol"))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener los usuarios: {ex.Message}");
            }
        }

        public async Task<UsuarioDtoOutput> Crear(UsuarioDtoInput dto)
        {
            try
            {
                string emailLimpio = dto.Email.Trim();

                bool existeEmail = await _context.Usuarios.AnyAsync(u => u.Email.ToLower() == emailLimpio.ToLower());
                if (existeEmail)
                {
                    throw new RecursoExistenteException($"Ya existe un usuario con el email '{emailLimpio}'.");
                }

                int rolesIdAsignado = dto.RolesId > 0 ? dto.RolesId : 2;
                string nombreLimpio = dto.Nombre.Trim();
                string apellidoLimpio = dto.Apellido.Trim();

                Usuario nuevoUsuario = new Usuario
                {
                    Nombre = nombreLimpio,
                    Apellido = apellidoLimpio,
                    Email = emailLimpio,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                    RolesId = rolesIdAsignado
                };

                _context.Usuarios.Add(nuevoUsuario);
                await _context.SaveChangesAsync();

                await _context.Entry(nuevoUsuario).Reference(u => u.Roles!).LoadAsync();
                string nombreCompleto = $"{nombreLimpio} {apellidoLimpio}".Trim();
                string nombreRol = nuevoUsuario.Roles?.NombreRoles ?? await ObtenerNombreRolAsync(rolesIdAsignado);

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se creó el usuario '{nombreCompleto}' (email: '{emailLimpio}', rol: '{nombreRol}').",
                    modulo: "Usuarios"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Usuario Creado",
                    mensaje: $"Creaste al usuario '{nombreCompleto}' exitosamente."
                );

                return new UsuarioDtoOutput(
                    nuevoUsuario.UsuarioId,
                    nuevoUsuario.Nombre,
                    nuevoUsuario.Apellido,
                    nuevoUsuario.Email,
                    nombreRol);
            }
            catch (RecursoExistenteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al crear el usuario: {ex.Message}");
            }
        }

        public async Task Actualizar(int id, UsuarioDtoInput dto)
        {
            try
            {
                var usuario = await _context.Usuarios
                    .Include(u => u.Roles)
                    .FirstOrDefaultAsync(u => u.UsuarioId == id);

                if (usuario == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el usuario con ID {id}.");
                }

                string emailNuevo = dto.Email.Trim();

                bool emailOcupado = await _context.Usuarios
                    .AnyAsync(u => u.Email.ToLower() == emailNuevo.ToLower() && u.UsuarioId != id);

                if (emailOcupado)
                {
                    throw new RecursoExistenteException($"El email '{emailNuevo}' ya pertenece a otro usuario.");
                }

                string nombreAnterior = usuario.Nombre;
                string apellidoAnterior = usuario.Apellido;
                string emailAnterior = usuario.Email;
                int rolIdAnterior = usuario.RolesId;
                string rolAnterior = usuario.Roles?.NombreRoles ?? await ObtenerNombreRolAsync(rolIdAnterior);

                string nombreNuevo = dto.Nombre.Trim();
                string apellidoNuevo = dto.Apellido.Trim();
                int rolIdNuevo = dto.RolesId > 0 ? dto.RolesId : rolIdAnterior;

                var cambios = new List<string>();
                if (!string.Equals(nombreAnterior, nombreNuevo, StringComparison.Ordinal))
                    cambios.Add($"nombre de '{nombreAnterior}' a '{nombreNuevo}'");
                if (!string.Equals(apellidoAnterior, apellidoNuevo, StringComparison.Ordinal))
                    cambios.Add($"apellido de '{apellidoAnterior}' a '{apellidoNuevo}'");
                if (!string.Equals(emailAnterior, emailNuevo, StringComparison.Ordinal))
                    cambios.Add($"email de '{emailAnterior}' a '{emailNuevo}'");
                if (rolIdAnterior != rolIdNuevo)
                {
                    string rolNuevo = await ObtenerNombreRolAsync(rolIdNuevo);
                    cambios.Add($"rol de '{rolAnterior}' a '{rolNuevo}'");
                }
                if (!string.IsNullOrEmpty(dto.Password))
                {
                    cambios.Add("contraseña actualizada");
                }

                usuario.Nombre = nombreNuevo;
                usuario.Apellido = apellidoNuevo;
                usuario.Email = emailNuevo;

                if (!string.IsNullOrEmpty(dto.Password))
                {
                    usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password);
                }

                if (dto.RolesId > 0)
                {
                    usuario.RolesId = dto.RolesId;
                }

                _context.Usuarios.Update(usuario);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string nombreCompletoNuevo = $"{nombreNuevo} {apellidoNuevo}".Trim();

                string accionBitacora = cambios.Count > 0
                    ? $"Se actualizó el usuario '{nombreCompletoNuevo}': {string.Join("; ", cambios)}."
                    : $"Se actualizó el usuario '{nombreCompletoNuevo}' sin cambios en sus datos.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: accionBitacora,
                    modulo: "Usuarios"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Usuario Actualizado",
                    mensaje: $"Actualizaste los datos del usuario '{nombreCompletoNuevo}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (RecursoExistenteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al actualizar el usuario: {ex.Message}");
            }
        }

        public async Task DarDeBajaConValidacionAsync(int idObjetivo, string passwordActual)
        {
            try
            {
                int usuarioIdActual = ObtenerUsuarioIdActual();

                if (idObjetivo == usuarioIdActual)
                {
                    throw new DatosLlegaronErradosException("No podés dar de baja la cuenta que tenés activa en este momento.");
                }

                if (string.IsNullOrWhiteSpace(passwordActual))
                {
                    throw new DatosLlegaronErradosException("Debés ingresar tu contraseña actual para confirmar la baja.");
                }

                var adminActual = await _context.Usuarios.FindAsync(usuarioIdActual);
                if (adminActual == null)
                {
                    throw new RecursoNoExisteException("No se encontró el usuario autenticado.");
                }

                bool passwordValida = BCrypt.Net.BCrypt.Verify(passwordActual, adminActual.PasswordHash);
                if (!passwordValida)
                {
                    throw new DatosLlegaronErradosException("La contraseña ingresada es incorrecta.");
                }

                await DarDeBaja(idObjetivo);
            }
            catch (DatosLlegaronErradosException) { throw; }
            catch (RecursoNoExisteException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al validar y dar de baja el usuario: {ex.Message}");
            }
        }

        public async Task DarDeBaja(int id)
        {
            try
            {
                var usuario = await _context.Usuarios.FindAsync(id);

                if (usuario == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el usuario con ID {id}.");
                }

                bool tieneProyectos = await _context.Proyectos.AnyAsync(p => p.UsuarioId == id);
                bool tieneVisitas = await _context.VisitasEntregas.AnyAsync(v => v.UsuarioId == id);

                if (tieneProyectos || tieneVisitas)
                {
                    throw new DatosLlegaronErradosException($"No se puede dar de baja al usuario '{usuario.Nombre} {usuario.Apellido}' porque tiene proyectos activos o visitas asignadas en la agenda.");
                }

                string nombreUsuario = $"{usuario.Nombre} {usuario.Apellido}".Trim();
                string emailUsuario = usuario.Email;

                _context.Usuarios.Remove(usuario);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se dio de baja al usuario '{nombreUsuario}' (email: '{emailUsuario}').",
                    modulo: "Usuarios"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Usuario Dado de Baja",
                    mensaje: $"Diste de baja al usuario '{nombreUsuario}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DatosLlegaronErradosException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al dar de baja el usuario: {ex.Message}");
            }
        }

        public async Task AsignarRol(int id, int nuevoRolesId)
        {
            try
            {
                var usuario = await _context.Usuarios
                    .Include(u => u.Roles)
                    .FirstOrDefaultAsync(u => u.UsuarioId == id);

                if (usuario == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el usuario con ID {id}.");
                }

                bool rolesExiste = await _context.Roles.AnyAsync(r => r.RolesId == nuevoRolesId);
                if (!rolesExiste)
                {
                    throw new RecursoNoExisteException($"El rol con ID {nuevoRolesId} no existe.");
                }

                string rolAnterior = usuario.Roles?.NombreRoles ?? await ObtenerNombreRolAsync(usuario.RolesId);
                string nombreUsuario = $"{usuario.Nombre} {usuario.Apellido}".Trim();

                usuario.RolesId = nuevoRolesId;
                _context.Usuarios.Update(usuario);
                await _context.SaveChangesAsync();

                await _context.Entry(usuario).Reference(u => u.Roles!).LoadAsync();
                string nombreRolNuevo = usuario.Roles?.NombreRoles ?? await ObtenerNombreRolAsync(nuevoRolesId);

                int usuarioIdActual = ObtenerUsuarioIdActual();

                string accionBitacora = !string.Equals(rolAnterior, nombreRolNuevo, StringComparison.Ordinal)
                    ? $"Se cambió el rol del usuario '{nombreUsuario}' de '{rolAnterior}' a '{nombreRolNuevo}'."
                    : $"Se mantuvo el rol '{nombreRolNuevo}' del usuario '{nombreUsuario}'.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: accionBitacora,
                    modulo: "Usuarios"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Rol Asignado",
                    mensaje: $"Asignaste el rol '{nombreRolNuevo}' al usuario '{nombreUsuario}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al cambiar el rol del usuario: {ex.Message}");
            }
        }
    }
}