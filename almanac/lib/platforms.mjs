// Switch once for the site, in-game reference and answer service.
export const windowsAndLinux = false;
export const altKey = windowsAndLinux ? "Alt" : "Alt or Option";

// Tools/Linux/LinuxBuilder.cs and build.sh. The public installer is still a Windows .exe.
export const linuxStart =
  "On 64-bit Linux with Vulkan, run Heliopause.x86_64 from the game folder.";
// Tools/Updater/src/view.rs (Play with an installed build), CrewSession.cs (matching builds).
export const macHelp =
  "Mac updates have ended. If the game is installed on your Mac, choose Play in the launcher, then Continue for your solo flight. To join friends on a newer build, switch to Windows or Linux.";
export const currentRequirements =
  "For Windows, use 64-bit Windows 10 or 11, Direct3D 12 (level 12.1) or Vulkan, a current graphics driver and internet for the first download. " +
  linuxStart;
