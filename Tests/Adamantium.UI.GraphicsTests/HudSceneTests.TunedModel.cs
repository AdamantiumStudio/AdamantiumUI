using System;
using Adamantium.Multiverse;

namespace Adamantium.UI.GraphicsTests;

public partial class HudSceneTests
{
    /// <summary>The view model of <see cref="TunedHud"/>: given the universe and left its own refresh rate, done with once
    /// its HUD is.</summary>
    public sealed class TunedModel(IUniverse universe, int refresh = 30) : IDisposable
    {
        public IUniverse Universe { get; } = universe;

        public int Refresh { get; } = refresh;

        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }
}
