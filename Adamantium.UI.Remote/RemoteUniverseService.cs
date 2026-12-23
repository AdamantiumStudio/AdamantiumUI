using Adamantium.Graphics.Core;
using Adamantium.Multiverse.Remote;

namespace Adamantium.UI.Remote;

internal sealed class RemoteUniverseService : IRemoteUniverseService
{
    private readonly IGraphicsDeviceService _deviceService;

    public RemoteUniverseService(IGraphicsDeviceService deviceService)
    {
        _deviceService = deviceService;
    }

    public async Task<IRemoteUniverse> ConnectAsync(string pipeName, CancellationToken cancellationToken)
    {
        var deviceUuid = _deviceService.MainGraphicsDevice?.GraphicsAdapter.DeviceUuid ?? Guid.Empty;
        var universe = new RemoteUniverse(_deviceService, deviceUuid);
        try
        {
            var connection = await UniverseHostConnection.ConnectAsync(pipeName, universe.Viewer, cancellationToken);
            universe.Attach(connection);
            return universe;
        }
        catch
        {
            universe.Dispose();
            throw;
        }
    }
}
