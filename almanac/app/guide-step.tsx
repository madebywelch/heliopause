import { Children } from "react";
import styles from "./guide-step.module.css";

const faces: Record<string, string> = { Square: "□", Circle: "○", Triangle: "△", Cross: "×" };
const controls =
  /(\b(?:Square|Circle|Triangle|Cross|D-pad (?:up|down|left)|[LR][123]|(?:left|right) stick|WASD|Space|Tab|[EWXRLCFIQ])\b|`|(?<=with )1\b|(?<=Press )3\b)/g;

function control(name: string) {
  if (faces[name])
    return (
      <span className={styles.face}>
        <span aria-hidden="true">{faces[name]}</span>
        <span className="sr-only">{name}</span>
      </span>
    );
  if (/^(D-pad|[LR]\d)|stick$/.test(name)) return <span className={styles.pad}>{name}</span>;
  if (name === "WASD") return Array.from(name, (key) => <kbd key={key}>{key}</kbd>);
  return <kbd>{name}</kbd>;
}

function instruction(line: string) {
  return Children.toArray(line.split(controls).map((part, i) => (i % 2 ? control(part) : part)));
}

export default function GuideStep({ body }: { body: string }) {
  // A blank line starts a group. Its first line doubles as the plain-text heading.
  if (!body.includes("\n\n"))
    return body.split("\n").map((line) => (
      <p key={line} className="mb-3 text-base">
        {line}
      </p>
    ));

  return body.split("\n\n").map((group) => {
    const [title, ...lines] = group.split("\n");
    const help = title.endsWith("?") || title === "In a crew";
    return (
      <div key={title} className={help ? styles.help : styles.moves}>
        <h3>{title}</h3>
        <ul>
          {lines.map((line) => (
            <li key={line}>{instruction(line)}</li>
          ))}
        </ul>
      </div>
    );
  });
}
