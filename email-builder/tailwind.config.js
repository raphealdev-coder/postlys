/** @type {import('tailwindcss').Config} */
export default {
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
  theme: {
    extend: {
      colors: {
        // single brand accent (Postlys orange)
        accent: {
          DEFAULT: "#ea580c",
          hover: "#c2410c",
          soft: "#fff7ed",
        },
      },
      boxShadow: {
        panel: "0 1px 2px rgba(16,24,40,0.04), 0 1px 3px rgba(16,24,40,0.06)",
        canvas: "0 1px 3px rgba(16,24,40,0.1), 0 8px 24px rgba(16,24,40,0.06)",
      },
    },
  },
  plugins: [],
};
