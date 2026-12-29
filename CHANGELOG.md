# Changelog

## 1.0.0.3

- The oldest NINA version is now 3.2.0.9001, the NINA 3.2 release the plugin is built against (.NET 8). It was wrongly set to 3.0.0.2001.
- Closing MetaGuide: if the start time of the MetaGuide that NINA opened could not be read, the copy is now only closed when NINA is its parent and it started after NINA did. Before, a MetaGuide opened by hand that got the same process number could have been closed.

## 1.0.0.2

- Clicking the MetaGuide.exe location box on the options page now opens a file window at the most likely folder, so MetaGuide.exe can be picked by clicking.

## 1.0.0.1

- Each of the three switches on the options page now has its name written beside it.

## 1.0.0.0

- First release. Replaces the Disconnect plugin with a new outline of three switches on the plugin's options page (Options, Plugins, Autoguider Assistant). They are saved separately for each NINA profile and are all off until turned on.
- Open MetaGuide when NINA starts. NINA can not open MetaGuide by itself, so the plugin does. If MetaGuide is already running, nothing is opened. MetaGuide.exe is found automatically; if it can not be found, its location can be entered on the options page.
- Close MetaGuide when NINA closes.
- Close PHD2 when NINA closes. NINA already opens PHD2 by itself, so there is no switch to open it.
- The two close switches only close a copy of MetaGuide or PHD2 that NINA itself opened. A copy opened by hand, or open before NINA, is left alone.
- The focuser move on Disconnect all is no longer part of the plugin.
