import { emailOTP } from "better-auth/plugins/email-otp"

const host = "heliopause.madebywelch.com"
const lifetimeMinutes = 5
export const issuer = `https://${host}`

export function options(env, baseURL = issuer) {
  return {
    database: env.DB,
    secret: env.SECRET,
    baseURL,
    plugins: [emailOTP({
      storeOTP: "hashed",
      expiresIn: lifetimeMinutes * 60,
      async sendVerificationOTP({ email, otp, type }) {
        if (type !== "sign-in") throw new Error("Only sign-in mail is supported")
        const response = await env.MAIL.fetch("https://capture.local/", {
          method: "POST",
          body: JSON.stringify({
            from: `accounts@${host}`, to: email,
            subject: "Your Heliopause sign-in code",
            text: `Your code is ${otp}. It expires in ${lifetimeMinutes} minutes.`,
          }),
        })
        if (!response.ok) throw new Error("Local mail capture failed")
      },
    })],
  }
}
