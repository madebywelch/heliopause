import type { ReactNode } from "react";
import Navigation from "../navigation";

export const metadata = {
  manifest: "/almanac/manifest.webmanifest",
  title: { default: "Heliopause Almanac", template: "%s · Heliopause Almanac" },
  description:
    "A field guide to the planets, moons, animals, plants, materials and ships of Heliopause.",
};

export default function AlmanacLayout({ children }: { children: ReactNode }) {
  return <Navigation>{children}</Navigation>;
}
