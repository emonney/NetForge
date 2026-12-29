# NetForge: the React client

React 19 with Vite, Tailwind and shadcn/ui, for the API in `NetForge.Server`.

## Run it

`dotnet run --project NetForge.Server` in the folder above starts the API and this client together. The app is at
**https://localhost:3000**.

To start only the client, run `npm install` once and then `npm run dev` here. The API has to be running too:
`vite.config.ts` passes `/api` and a few other addresses on to `https://localhost:7000`.

## Commands

| Command | What it does |
|---|---|
| `npm run dev` | The dev server. It updates the page when you save a file |
| `npm run build` | Checks the types, then makes a production build in `dist/` |
| `npm run typecheck` | Checks the types only |
| `npm run lint` | ESLint |
| `npm run preview` | Serves the production build |

`dotnet publish` on the server builds this client and puts it in the published app.

## Languages

Texts are in `src/locales/{language}.json` and used with `t('some.key')`. To add a language, add its file and an entry in
`src/i18n.config.ts`.
