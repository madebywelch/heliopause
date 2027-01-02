// Keep the existing Mac control hints separate from public downloads.
export const windowsAndLinux = false;
export const altKey = windowsAndLinux ? "Alt" : "Alt or Option";

export const downloads = {
  Windows: "https://dl.playheliopause.com/HeliopauseSetup.exe",
  Linux: "https://dl.playheliopause.com/linux/Heliopause-Linux.tar.zst",
};

// Tools/Linux/build.sh and the public Linux archive for 0556.
export const linuxNeeds =
  "Linux needs a 64-bit PC, a graphics card with Vulkan and a current driver.";
export const linuxStart =
  "Choose Download for Linux (about 600 MB).\nUnpack the archive.\nOpen the Heliopause folder and run Heliopause.x86_64.\nThe game won’t update itself on Linux. Download it again for a new version.";
export const currentRequirements =
  "For Windows, use 64-bit Windows 10 or 11, Direct3D 12 (level 12.1) or Vulkan, a current graphics driver and internet for the first download. " +
  linuxNeeds;
