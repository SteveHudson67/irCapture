@echo off
rem Example batch edit for the Sceptre project: adds the hidden Sony codes found with the "Send Sony test command"
rem tool and removes the guessed codes. Edit the names first if you like, and run it from the folder that holds
rem Sceptre_TV.json. Back up the project files before trying it.
rem
rem Commands 71 (unknown input) and the missing HDMI 1 are left out on purpose.

set IRC=dotnet run --project "%~dp0..\src\IrCapture.Console" --

rem 1. Delete the guessed buttons, add the real hidden codes, and set the repeat for the whole remote.
%IRC% --project Sceptre_TV.json ^
  --delete power_on --delete power_off --delete source_hdmi1 --delete source_hdmi2 --delete source_hdmi3 ^
  --add-sony "Source Antenna=64" ^
  --add-sony "Source AV=65" ^
  --add-sony "Source HDMI 3=67" ^
  --add-sony "Source YPbPr=69" ^
  --add-sony "Source HDMI 2=73" ^
  --add-sony "Picture Mode=90" ^
  --add-sony "Aspect Ratio=98" ^
  --repeat 4x28

rem 2. Keep the number keys and the rarely used hidden codes out of the way in Home Assistant.
%IRC% --project Sceptre_TV.json ^
  --disable "num_*" ^
  --disable "Picture Mode" --category "Picture Mode=config" ^
  --disable "Aspect Ratio" --category "Aspect Ratio=config"

rem 3. Show the result.
%IRC% --project Sceptre_TV.json --list
