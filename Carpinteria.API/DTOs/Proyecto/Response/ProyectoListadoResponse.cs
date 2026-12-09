namespace TP5_Servicios_API_REST.DTOs.Proyecto.Response
{
    public record ProyectoListadoResponse(
        int ProyectoId,
        string NombreProyecto,
        int ClienteId,
        string NombreCliente,
        int UsuarioId,
        string NombreResponsable,
        int EstadoId,
        string NombreEstado,
        int EstadoTallerId,
        string EstadoTaller,
        DateTime FechaCreacion
    );
}