using Library.Application.Interfaces;

namespace Library.Api.Workers
{
    public class TrashPurgeWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<TrashPurgeWorker> _logger;

        public TrashPurgeWorker(IServiceScopeFactory scopeFactory,
            IConfiguration configuration,
            ILogger<TrashPurgeWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        /// <summary>
        /// Método que administra la ejecución periódica del servicio de eliminación automática de la papelera, validando su configuración y controlando los intervalos de ejecución, la cancelación y los errores del proceso.
        /// </summary>
        /// <param name="stoppingToken">Type: CancellationToken - Token de cancelación que permite detener la ejecución del servicio</param>
        /// <returns>Type: Task - Tarea asincrónica que representa la ejecución del servicio en segundo plano</returns>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var enabled = _configuration.GetValue<bool>("TrashPurge:Enabled");

            if (!enabled)
            {
                _logger.LogInformation("La eliminación automática de papelera está deshabilitada.");
                return;
            }

            var intervalMinutes = _configuration.GetValue<int>("TrashPurge:IntervalMinutes", 60);

            if (intervalMinutes <= 0)
                throw new InvalidOperationException("El intervalo de eliminación automática no es válido.");

            _logger.LogInformation("Servicio de eliminación automática iniciado. Intervalo: {IntervalMinutes} minutos.", intervalMinutes);

            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

            try
            {
                do
                {
                    try
                    {
                        await PurgeExpired(stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error durante el proceso automático de papelera.");
                    }
                }
                while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {

            }

            _logger.LogInformation("Servicio de eliminación automática finalizado.");
        }

        /// <summary>
        /// Método que consulta y procesa secuencialmente los elementos de la papelera cuyo periodo de retención ha vencido o cuya eliminación definitiva se encuentra pendiente, registrando los resultados y errores de cada operación.
        /// </summary>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación de la operación</param>
        /// <returns>Type: Task - Tarea asincrónica que representa el procesamiento de los elementos pendientes de eliminación definitiva</returns>
        private async Task PurgeExpired(CancellationToken cancellationToken)
        {
            List<int> trashIds;

            await using (var scope = _scopeFactory.CreateAsyncScope())
            {
                var trashApplication = scope.ServiceProvider.GetRequiredService<ITrashApplication>();

                trashIds = await trashApplication.GetPurgeCandidates(cancellationToken);
            }

            if (!trashIds.Any())
            {
                _logger.LogInformation("No hay elementos pendientes de eliminación definitiva.");
                return;
            }

            _logger.LogInformation("Iniciando eliminación automática de {Total} elementos.", trashIds.Count);

            var completed = 0;
            var failed = 0;

            foreach (var trashId in trashIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();

                    var trashApplication = scope.ServiceProvider.GetRequiredService<ITrashApplication>();

                    var result = await trashApplication.Purge(trashId, documentVersionId: null, userId: null, userLogin: "CALCO AUTOMÁTICO", automatic: true, cancellationToken: cancellationToken);

                    completed++;

                    _logger.LogInformation("Papelera ID: {TrashId}. Carpetas: {Folders}, documentos: {Documents}, versiones: {Versions}, archivos: {Files}.", trashId, result.deleted_folders, result.deleted_documents, result.deleted_versions, result.deleted_files);
                }
                catch (KeyNotFoundException ex)
                {
                    _logger.LogInformation("El elemento de papelera {TrashId} ya no se encuentra disponible: {Message}.", trashId, ex.Message);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failed++;

                    _logger.LogError(ex, "Error al eliminar automáticamente el elemento de papelera {TrashId}.", trashId);
                }
            }

            _logger.LogInformation("Proceso automático finalizado. Eliminaciones exitosas: {Completed}. Eliminaciones fallidas: {Failed}.", completed, failed);
        }
    }
}