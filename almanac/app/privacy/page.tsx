export const metadata = {
  title: "Report privacy | Heliopause",
  description: "What you send in a Heliopause report, who may see it and when we delete it.",
  alternates: { canonical: "/privacy/" },
};

export default function ReportPrivacy() {
  return (
    <main className="wrap py-10 sm:py-16">
      <article className="max-w-[58ch] space-y-5">
        <h1 className="text-4xl sm:text-6xl">Report privacy</h1>
        <p>
          When you send a report, we receive your screenshot, your note, entries from the game log
          and details about your game and device.
        </p>
        <p>
          If you’re signed in, you can send temporary proof of sign-in with your report. If your
          account is trusted, the game director can receive your note, screenshot and build number.
        </p>
        <p>
          We use your report to investigate the problem. Our team and outside services that help us
          check reports may see it.
        </p>
        <p>We keep reports while we need them, then delete them.</p>
        <p>
          For privacy questions, email{" "}
          <a
            className="wrap-anywhere text-(--gold) underline"
            href="mailto:privacy@playheliopause.com"
          >
            privacy@playheliopause.com
          </a>
          .
        </p>
      </article>
    </main>
  );
}
