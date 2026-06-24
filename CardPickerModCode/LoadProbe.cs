using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace CardPickerMod.CardPickerModCode;

internal static class LoadProbe
{
    [ModuleInitializer]
    internal static void MarkAssemblyLoaded()
    {
        try
        {
            string path = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.DesktopDirectory
                ),
                "CardPickerMod_loaded.txt"
            );

            File.AppendAllText(
                path,
                $"Assembly loaded: {DateTime.Now:O}{Environment.NewLine}"
            );
        }
        catch
        {
        }
    }
}