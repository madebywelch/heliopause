export default function NotFound() {
  return (
    <main className="wrap py-20">
      <p className="label">Heliopause · 404</p>
      <h1 className="my-6">Page not found</h1>
      <div className="flex flex-wrap items-center gap-6">
        <a className="button" href="/almanac/">
          Search the Almanac
        </a>
        <a href="/">Back to Heliopause</a>
      </div>
    </main>
  );
}
