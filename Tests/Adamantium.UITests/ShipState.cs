using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Adamantium.UITests;

internal enum ShipState
{
    [Display(Name = "In the dock")] Docked,
    [Description("On its way")] Flying,
    Lost
}
