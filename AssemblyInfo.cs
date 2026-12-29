using System.Reflection;
using System.Runtime.InteropServices;

// This is the identity NINA shows on its Plugins page.
[assembly: Guid("9c387e00-432b-4060-8a27-ba93f3895c2c")]
[assembly: AssemblyTitle("Autoguider Assistant")]
[assembly: AssemblyDescription("Three switches for your autoguider programs: open MetaGuide when NINA starts, close MetaGuide when NINA closes, close PHD2 when NINA closes. Only a copy that NINA itself opened is ever closed.")]
[assembly: AssemblyCompany("Red over Blue Astronomy")]
[assembly: AssemblyProduct("Autoguider Assistant")]
[assembly: AssemblyCopyright("Copyright 2026 Red over Blue Astronomy")]
[assembly: AssemblyVersion("1.0.0.3")]
[assembly: AssemblyFileVersion("1.0.0.3")]

// Oldest NINA this plugin accepts: the NINA 3.2 release it is built against (.NET 8, NINA.Plugin 3.2.0.9001).
[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.2.0.9001")]
[assembly: AssemblyMetadata("Homepage", "https://github.com/Red-over-Blue-Astronomy/NINA_Autoguider_Assistant_RoBA")]
[assembly: AssemblyMetadata("License", "MPL-2.0")]
[assembly: AssemblyMetadata("LicenseURL", "https://www.mozilla.org/en-US/MPL/2.0/")]
[assembly: AssemblyMetadata("Repository", "https://github.com/Red-over-Blue-Astronomy/NINA_Autoguider_Assistant_RoBA")]
[assembly: AssemblyMetadata("ChangelogURL", "https://github.com/Red-over-Blue-Astronomy/NINA_Autoguider_Assistant_RoBA/blob/main/CHANGELOG.md")]
// The logo NINA shows next to the plugin name (36 and 52 pixels on screen). It must be a public https link.
[assembly: AssemblyMetadata("FeaturedImageURL", "https://raw.githubusercontent.com/Red-over-Blue-Astronomy/NINA_Autoguider_Assistant_RoBA/main/logo.png")]
[assembly: AssemblyMetadata("ScreenshotURL", "")]
[assembly: AssemblyMetadata("AltScreenshotURL", "")]
[assembly: AssemblyMetadata("Tags", "Guiding,PHD2,MetaGuide,Autoguider")]
[assembly: AssemblyMetadata("LongDescription", @"Three switches on this plugin's options page, saved separately for each NINA profile. All three are off until you turn them on.

Open MetaGuide when NINA starts: NINA can not open MetaGuide by itself, so the plugin does it. If MetaGuide is already running, nothing is opened. The plugin finds MetaGuide.exe on its own; if it can not, click the location box on the options page and pick it.

Close MetaGuide when NINA closes, and Close PHD2 when NINA closes: the program's window is asked to close, like clicking the X. NINA already opens PHD2 by itself, so there is no switch to open it.

The close switches only close a copy of MetaGuide or PHD2 that NINA itself opened. A copy that you opened yourself, or that was already open before NINA, is never closed. PHD2 is only closed when the PHD2 server address in the NINA profile is this computer.

Everything it does is written to the NINA log with the words 'Autoguider Assistant'.")]
