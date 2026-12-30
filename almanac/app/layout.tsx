import "./style.css";
import type { ReactNode } from "react";

export const metadata = {
  metadataBase: new URL("https://playheliopause.com"),
  icons: {
    icon: [16, 32, 48].map((size) => ({
      url: `/almanac/brand/${size}.png`,
      sizes: `${size}x${size}`,
      type: "image/png",
    })),
    apple: { url: "/almanac/brand/180.png", sizes: "180x180" },
  },
  title: "Heliopause",
  description: "Heliopause is a first-person space exploration game.",
};
export default function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body id="top">{children}</body>
    </html>
  );
}
