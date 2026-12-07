# Walter Jobs

A local C# and .NET job tracker built with Blazor Interactive Server on .NET 10. Run it from the repository root:

```sh
dotnet run --no-launch-profile --urls http://127.0.0.1:5042
```

Open [the dashboard](http://127.0.0.1:5042). Fetch new listings, open the original application page, and record application status after you apply. Save individual jobs as JSON or download all saved jobs from the sidebar.

## Sources

- **ProjectMatch** provides C#/.NET listings, including GULP and freelancermap when those boards appear in its index.
- **DevsAnywhere** provides remote .NET listings. Fetch details on an individual result if you need more than the board summary.
- **Upwork** uses its official GraphQL search. Set the environment variable `Jobs__UpworkAccessToken` with an approved OAuth access token before launching. If required for your account, set `Jobs__UpworkTenantId` too. Refresh an expired token independently.
- **GULP, freelancermap, and Aplitrak** listing URLs can be entered directly to fetch available public structured listing data. The manual form covers restricted pages and listings with missing metadata.

The dashboard reports fetch failures per source. Imported content depends on what each board exposes. Structured listing fields are retained in `sourceFields` alongside normalized values. Listings from search remain in memory until saved. The app opens the original site for applications and records your status locally.

## JSON files

Each saved record lives at `App_Data/jobs/<id>.json`. Set `Jobs__DataDirectory` to use a different local folder. Each file includes the job, save date, and optional application date. The dashboard is designed for personal use on localhost. A deployment reachable by others would need authentication and persistent storage.
