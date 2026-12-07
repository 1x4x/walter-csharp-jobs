# Walter Jobs

Walter Jobs is a dark-mode workspace for finding C# and .NET gigs, short contracts, and remote roles. It runs locally on .NET 10 with Blazor Interactive Server and stores saved jobs in plain JSON files.

![Saved jobs dashboard with two demo listings, application status, and JSON download buttons](docs/screenshots/saved-jobs.jpg)

*The screenshots use fictional demo listings.*

## What you can do

| | Feature | How it works |
| --- | --- | --- |
| 🔎 | Discover jobs | Fetch listings and filter by source, title, skill, company, or location. |
| ➕ | Add a listing | Paste an HTTPS job URL, fetch the details when available, and fill in any missing fields. |
| 📁 | Keep a shortlist | Save one job or all filtered results. Download individual records or export your entire shortlist as JSON. |
| ✅ | Track applications | Open the original application page to apply, then select **Mark applied** to track it locally. |

## 🚀 Quick start

Install the .NET 10 SDK, then run these commands:

```sh
git clone https://github.com/1x4x/walter-csharp-jobs.git
cd walter-csharp-jobs
dotnet run --no-launch-profile --urls http://127.0.0.1:5042
```

Open [the local dashboard](http://127.0.0.1:5042) and select **Fetch jobs** or **Add listing**.

## 🌐 Job sources

| Source | Available through |
| --- | --- |
| ProjectMatch | C# and .NET search results, including GULP and freelancermap listings when indexed. |
| DevsAnywhere | Remote .NET search results. Use **Fetch details** for an individual listing. |
| Upwork | Official GraphQL search with an approved OAuth access token. Set `Jobs__UpworkAccessToken` before launch and `Jobs__UpworkTenantId` if required by your account. |
| GULP, freelancermap, and Aplitrak | Paste a listing URL to import public structured details when available. You can enter details manually if a page restricts access or lacks metadata. |

After a fetch, expand **Source results** to see how many jobs each board returned and any errors.

<details>
<summary>Screenshot of the Add listing form</summary>

![Discover page with the Add listing form, URL field, and Save to JSON button](docs/screenshots/add-listing.jpg)

</details>

## 💾 JSON storage

The app writes one file per saved listing at `App_Data/jobs/<id>.json`. Each file includes the normalized listing, the save date, and an application date when marked applied. When structured source data is available, the app retains it under `sourceFields`. Search results stay in memory until you save them.

Set `Jobs__DataDirectory` to choose another folder. Use **Export all saved JSON** in the sidebar to download the whole shortlist. The app is designed for personal use on localhost. A shared deployment needs authentication and persistent storage.
