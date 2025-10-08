/** @type {import('tailwindcss').Config} */
module.exports = {
  content: [
    './src/Server/**/*.{razor,cshtml,html,js}',
    './src/Shared/**/*.{razor,cshtml,html,js}'
  ],
  theme: {
    extend: {
      colors: {
        // Rebrand primary accents to a rich purple palette by overriding
        // the commonly used `indigo` and `sky` scales across the app.
        // This keeps existing utility classes working while shifting
        // the visual theme to purples.
        indigo: {
          50:  '#faf5ff',
          100: '#f3e8ff',
          200: '#e9d5ff',
          300: '#d8b4fe',
          400: '#c084fc',
          500: '#a855f7',
          600: '#9333ea',
          700: '#7e22ce',
          800: '#6b21a8',
          900: '#581c87',
          950: '#3b0764',
        },
        sky: {
          50:  '#faf5ff',
          100: '#f3e8ff',
          200: '#e9d5ff',
          300: '#d8b4fe',
          400: '#c084fc',
          500: '#a855f7',
          600: '#9333ea',
          700: '#7e22ce',
          800: '#6b21a8',
          900: '#581c87',
          950: '#3b0764',
        },
      },
    },
  },
  plugins: [],
};
