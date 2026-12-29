using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.IOS.UIKit;
using Adamantium.UI.Core.Input;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>What a drag out of a window carries, as UIKit has it. Main thread.</summary>
internal static class IOSDragItems
{
    /// <summary>The items of <paramref name="package"/> (<see cref="UIDragItem"/>), an NSArray, never empty: one for
    /// each file, the first with all else the package has.</summary>
    internal static IntPtr Create(IDataPackage package)
    {
        // Promised files are made now, as their number has to be known; but for a picture's, which goes as a picture.
        var files = package.IsDeferred(DataFormats.Files) && package.Contains(DataFormats.Image)
            ? []
            : package.Get(DataFormats.Files) as IEnumerable<string> ?? [];
        var providers = files.Select(NSItemProvider.CreateOfFile).Where(provider => provider != IntPtr.Zero).ToList();
        if (providers.Count == 0)
        {
            providers.Add(NSItemProvider.Create());
        }

        IOSDraggedData.Register(providers[0], package);
        var items = providers.ConvertAll(UIDragItem.Create);
        providers.ForEach(NSObject.Release);
        return NSArray.Create(CollectionsMarshal.AsSpan(items));
    }
}
