import "./style.css";
import type { ReactNode } from "react";
import Navigation from "./navigation";

export const metadata = {
  manifest: "/manifest.webmanifest",
  icons: {
    icon: [16, 32, 48].map((size) => ({
      url: `/brand/${size}.png`,
      sizes: `${size}x${size}`,
      type: "image/png",
    })),
    apple: { url: "/brand/180.png", sizes: "180x180" },
  },
  title: { default: "Heliopause Almanac", template: "%s · Heliopause Almanac" },
  description: "A field guide to the worlds, animals, plants, materials and ships of Heliopause.",
};
export default function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body id="top">
        <Navigation>{children}</Navigation>
      </body>
    </html>
  );
}
