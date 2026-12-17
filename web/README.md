# Dashboard

Shows actual and simulated electricity prices for one trading day.

Start the database and the API first (from the repo root), then the dashboard:

```
docker compose up -d
dotnet run --project src/Simulator.Api

cd web
npm install
npm run dev
```
