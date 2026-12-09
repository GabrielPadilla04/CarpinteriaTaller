namespace FrontendCarpinteria.Services
{
    public class MenuDrawerService
    {
        public event Action? OnAbrirMenuSolicitado;

        public void SolicitarAbrirMenu()
        {
            OnAbrirMenuSolicitado?.Invoke();
        }
    }
}