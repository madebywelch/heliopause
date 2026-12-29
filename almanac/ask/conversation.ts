export const maxBytes = 2048;
export const turns = 3;
export const turnLength = 600;

export function requestBody(question: string, previous: string[]) {
  const history = previous.slice(-turns);
  const encoder = new TextEncoder();
  let body = JSON.stringify({ question, history });
  while (history.length && encoder.encode(body).length > maxBytes) {
    history.shift();
    body = JSON.stringify({ question, history });
  }
  return body;
}
