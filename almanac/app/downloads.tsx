"use client";

import { useEffect, useState } from "react";
import { downloads } from "../lib/platforms.mjs";

export default function Downloads() {
  const [linuxFirst, setLinuxFirst] = useState(false);
  useEffect(() => {
    setLinuxFirst(/Linux/i.test(navigator.userAgent) && !/Android/i.test(navigator.userAgent));
  }, []);

  const platforms = Object.entries(downloads);
  return (
    <div className="downloads">
      {(linuxFirst ? platforms.reverse() : platforms).map(([name, href]) => (
        <a key={name} className="button" href={href}>
          Download for {name}
        </a>
      ))}
    </div>
  );
}
