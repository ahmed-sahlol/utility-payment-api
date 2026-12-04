/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{js,jsx}'],
  theme: {
    extend: {
      fontFamily: {
        sans: ['Inter', 'ui-sans-serif', 'system-ui', '-apple-system', 'Segoe UI', 'sans-serif'],
      },
      colors: {
        brand: { DEFAULT: '#0F6E56', dark: '#0A4A3B', soft: '#EAF4F0' },
        page: '#F5F7F8',
        ink: '#12201C',
        muted: '#66756F',
        line: '#E4EAE8',
      },
      boxShadow: {
        card: '0 1px 2px rgba(16,24,40,.04), 0 2px 8px rgba(16,24,40,.05)',
        pop: '0 8px 24px rgba(15,110,86,.22)',
      },
    },
  },
  plugins: [],
};
