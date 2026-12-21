# PayrollAgent

Payroll and employee records for small businesses in India (under 50
employees). See [docs/MVP-SPEC.md](docs/MVP-SPEC.md) for what the MVP covers
and the statutory rules it uses.

## Run it locally

You need Node.js 22 or newer and PostgreSQL 15 or newer.

```bash
npm install                 # also generates the Prisma client
cp .env.example .env        # then edit DATABASE_URL and BETTER_AUTH_SECRET
npx prisma migrate deploy   # creates the tables
npm run dev                 # http://localhost:3000
```

Open the app, create the owner account, then fill in the business profile.

On Windows, the simplest PostgreSQL is the installer from
postgresql.org, or a free hosted database (Neon, Supabase) whose
connection string goes in `DATABASE_URL`.

## Scripts

| Command | What it does |
| --- | --- |
| `npm run dev` | Start the app in development mode |
| `npm test` | Run the unit tests |
| `npm run typecheck` | Type-check the project |
| `npm run lint` | Lint the project |
| `npm run db:migrate` | Create and apply a migration after editing `prisma/schema.prisma` |

## Branches

Never commit to `main`. Each change goes on its own `cc/<topic>` branch and
is merged through a pull request after review.
