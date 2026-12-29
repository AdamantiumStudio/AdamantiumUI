using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace Adamantium.UI.Controls;

/// <summary>What a value of an enum is called where a list of them is shown with no template.</summary>
internal static class EnumNames
{
    /// <summary>Its name from <see cref="DisplayAttribute"/>, else its <see cref="DescriptionAttribute"/>, else its name in
    /// the code.</summary>
    public static string Of(Enum value)
    {
        var name = value.ToString();
        if (value.GetType().GetField(name) is not { } field)
        {
            return name;
        }

        return field.GetCustomAttribute<DisplayAttribute>()?.GetName()
               ?? field.GetCustomAttribute<DescriptionAttribute>()?.Description
               ?? name;
    }
}
