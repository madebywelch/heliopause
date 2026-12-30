import { download } from "./guide";

export const metadata = { alternates: { canonical: "/" } };

export default function Home() {
  return (
    <main className="wrap flex min-h-svh flex-col justify-center gap-6 py-8">
      <h1>
        <img src="/almanac/brand/Name.svg" alt="Heliopause" className="w-full" />
      </h1>
      <img
        src="/almanac/orbit.webp"
        alt="Kestrel above the blue edge of Vesper."
        width="1680"
        height="945"
        className="max-h-[62svh] object-cover"
      />
      <div className="flex flex-wrap items-center justify-between gap-5">
        <a className="button" href={download}>
          Download for Windows
        </a>
        <a href="/almanac/">Explore the Almanac ↗</a>
      </div>
    </main>
  );
}
