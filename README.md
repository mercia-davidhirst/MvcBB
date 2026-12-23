# MvcBB

A modern bulletin-board (forum) system built on ASP.NET Core (.NET 10),
structured as a two-tier MVC + API application with a swappable persistence
layer and a drop-in mod framework. MvcBB is white-label: site name, logo,
welcome text and footer are all set from the admin panel, so the same build
can run any community.

## Architecture

- **MvcBB.App** — the public-facing MVC web app (Razor views, controllers).
  Talks to `MvcBB.API` over HTTP/JWT; holds no direct database access itself.
  Browser sessions use a cookie; the API's JWTs are only used for the App's
  own outbound calls to the API.
- **MvcBB.API** — the backend API. Issues JWTs (per-user login tokens and a
  client-credentials token for anonymous/service calls), hosts all business
  logic, and delegates persistence to whichever repository implementation is
  configured.
- **MvcBB.Shared** — DTOs/request-response models, repository interfaces and
  shared services (BBCode parsing, rank calculation, word filtering, password
  policy validation, image path/signature checks) used by both the App and API.
- **MvcBB.ModKit** — the contract for drop-in mods (`IApiMod`, `IAppMod`,
  `ModLoader`). Mods are built in their own separate solutions against this
  assembly and never live in this one.
- **MvcBB.API.InMemory / MvcBB.API.SQL / MvcBB.API.PostgreSql** — three
  interchangeable backend implementations behind the same repository
  interfaces, selected via the `DataProvider` setting in
  `MvcBB.API/appsettings.json`. **InMemory is the default and the only
  backend this app is actually run and tested against day to day.** The SQL
  Server and PostgreSQL implementations are written for architectural
  completeness and call stored procedures/functions that live in
  `Database/SQL` and `Database/PostGresSql` (see those folders' install
  scripts).

## Functionality

### Forums
- Boards, organized into nested categories (unlimited depth), each optionally
  marked private (hidden from anyone not signed in).
- Threads: create, reply, edit, lock, sticky, delete (soft-delete with a
  reason, author attribution preserved).
- Posts: BBCode formatting with a toolbar and live preview, smilies, a single
  attached image, quoting another post, edit history, like/unlike (updates in
  place, without reloading the page).
- **Spoilers**: `[spoiler]text[/spoiler]` or `[spoiler=Title]text[/spoiler]`
  hides text in a box the reader clicks to open. Spoiler text stays hidden in
  plain-text summaries too (notifications, recent posts).
- **@mentions**: `@Name`, or `@"Some Name"` for a username with spaces or
  other characters. The editor suggests members as you type after `@`. A
  mention of a real member links to their profile and notifies them (not
  when it's inside a quote or code block, and not again when the post is
  edited).
- **Draft autosave**: what a member types into a new discussion, reply or
  edit is saved in their browser as they go. If the page is closed, the
  session expires or posting fails, opening that editor again offers to
  restore the draft. A draft is deleted once its post has been saved, and
  drafts older than 14 days are cleared. Drafts never leave the browser.
- **Paged discussions**: a thread shows a page of posts at a time ("Posts
  per page" in Admin > Settings, default 20), paged in the database, with
  page links above and below. Links to a particular post (quotes, search
  results, recent posts, reports, notifications) open the page it's on, the
  last-post links open the last page, and a member who opens at their first
  unread post lands on whichever page that is.
- Thread polls: single-choice, attached only at thread-creation time, with
  live vote counts and results.
- Thread statistics: reply count, view count, total likes, participant count,
  last poster — shown on every thread listing (home page, board index, board
  details) via a shared component, and on the thread itself. Likes and
  participant counts are maintained as stored counters, updated inline as
  likes/replies happen, rather than recomputed on every page load.
- Thread "watch"/subscribe: opt in to notifications on new replies, choosing
  private-message and/or email delivery independently.
- Thread activity-status icon (hot/active/cool/dormant/none), shown next to
  the thread title on both the thread page and board listings, based on reply
  count and time since last activity.
- Sticky, locked and imported-content markers shown before a thread title,
  shared by the board listings and the home page.
- Board categories can be collapsed/expanded from the board listing page,
  with the collapsed state remembered per-browser.
- Boards load their list of threads up front; each board's most recent
  threads are fetched on demand via a "show recent threads" button, so a
  board index with many boards no longer waits on every board's threads to
  load before the page renders.
- Inactive boards are hidden from everyone except Administrators.
- One shared visibility rule decides who can see every board, thread and
  post (active/private boards, deleted content), so every page and API
  endpoint agrees.
- Posts/threads imported from a legacy forum are flagged and shown with a
  small icon, to distinguish migrated content from content created natively.

### Home page
- **Latest Discussions**: the 10 most recently active threads across every
  board the visitor can see, ordered by last post (then creation date), each
  showing its sticky/locked/imported markers, activity icon, reply count,
  starter, board, and last poster with the time of the last post.
- Forum statistics (members, threads, posts, active users in the last 7
  days) and a "Newest Members" list, all computed as counts/sorted pages at
  the data layer rather than by loading every member or thread. The post
  total comes from each board's stored post count, so it reflects the whole
  forum rather than just the threads on screen.
- Quick links to Boards, Members, Team and Search, plus the admin-set site
  title and welcome message.

### Members & profiles
- **Remember me** on login: ticked, the member stays signed in on that
  device (30 days from their last visit by default); unticked, they're
  signed out when the browser closes.
- Logging in returns the member to the page that asked them to.
- Registration, login, password reset (emailed link — logged to console in
  the absence of a configured SMTP server), profile editing, avatar upload,
  and an optional birthday (day and month, year optional).
- Optional **Cloudflare Turnstile** challenge on the registration form,
  switched on by setting a Turnstile site key and secret key.
- Registration can be turned off entirely from the admin settings, leaving
  account creation to admins only.
- Post-count-based **ranks** (admin-configurable ladder of titles, e.g.
  "Newbie" → "Forum God"), computed live from each member's post count.
- Admin-only **custom titles** that override a member's computed rank
  entirely, for anyone the admin wants to give a unique title to.
- Member directory (sortable/searchable) and a "Team" page listing
  Administrators/Moderators.
- Private messaging (PMs) between members, with an on-screen toast alert and
  a live-updating unread-count badge for new messages.
- **Notification centre**: a bell in the navbar, with a live unread count,
  opens one list of everything involving the member: replies in discussions
  they started or watch, @mentions, quotes of their posts, likes, private
  messages, and moderators' decisions on their held posts. Each member gets
  one notification per post at most, never about their own posts and never
  about boards they can't see. Opening a discussion or message marks its
  notifications as read, and read notifications are cleared after 90 days.

### Moderation & content tools
- Three roles (User, Moderator, Administrator) plus a `Deleted` state used
  for anonymizing removed accounts (existing posts/threads keep a generic
  author rather than being deleted outright). Administrators and Moderators
  are marked with a role icon next to their username on every post, and
  role colour (red/green/blue/grey) is consistent across the member
  directory and profile pages.
- Content reporting (posts, threads, users) with an admin review queue.
- **Report an issue**: a bug icon next to the user menu lets any signed-in
  member report a problem with the site itself, optionally with the page
  they were on. These arrive in the same review queue as a "Site issue"
  report and follow the same status/notes workflow.
- **Open reports alert**: moderators and administrators get a navbar flag
  with a live count of reports still Pending or Investigating, plus an
  on-screen toast when a new one arrives (refreshed the same way as the
  unread PM badge).
- **Moderation queue**: optionally hold new members' posts (their first one,
  or first few, set in Moderation > Settings) until a moderator approves
  them. A held post isn't visible anywhere else. Approving publishes it as
  if it had just been posted; turning it down (with an optional reason)
  deletes it. Either way the member gets a notification. Moderators and
  administrators see a navbar badge with the number waiting.
- **Moderation log**: every action by a moderator or administrator
  (approving or turning down held posts, deleting or editing others' posts,
  locking, pinning, renaming and deleting threads, locking members, changing
  roles and custom titles, anonymizing, updating reports, changing
  moderation settings) is recorded with who, when, what and any reason.
- Site-wide search across threads, posts and members. Results stop at a
  maximum page depth (default 50) and each query has a time limit (default 10
  seconds); beyond either, the search page asks the visitor to narrow their
  search rather than loading slowly or failing (see `Search` under
  Configuration).
- Admin-managed **word filter**: a censor list applied to post content and
  thread titles at write time (so stored data is already clean, not filtered
  only at render time).
- Admin-managed BBCode tag reference and smilie library.

### Site administration
- Admin dashboard linking every management area: Announcements, BBCode,
  Boards, Email Users, Logs, Moderation, Ranks, Redirects, Reports, Settings,
  Smilies, Traffic, Users, Word Filter, plus Mods.
- **Redirects**: send old addresses to their new pages, for links that
  outlive a move to MvcBB. Each rule maps a source (a path, with an optional
  query string) to a target on this site, answered with a 301 (the default)
  or a 302. `{name}` in the source captures part of the address and
  `{name:int}` only digits; either is filled into the target, so
  `/thread.php?threadid={threadId}` can send to `Threads/Details/{threadId}`.
  Matching ignores case and a trailing slash, and extra query values in the
  request are allowed; the most specific rule wins, and rules can be switched
  off without deleting them. Targets must be paths on the site (no web
  addresses, `//` or backslashes), and a rule that would loop back to its own
  source, directly or through other rules, is refused. Each rule shows how
  often it has been used and when last. Redirects never apply to the admin
  pages or the sign-in page, so a mistaken rule can't lock you out. Rules are
  kept in the database, held in the App's memory, and refreshed straight
  away when changed in Admin > Redirects (see `Redirects` under
  Configuration).
- **Logs**: the warnings and errors the site reports (the App's own, including
  startup warnings such as the cookie key folder not being writable), kept in
  the database so an administrator can read them on Admin > Logs without
  access to the server's console or files. Each entry has its time, level
  (Warning, Error or Critical), the part of the code that reported it, the
  message and any exception with its stack trace; the page filters by level,
  pages through them newest first, and has a "Clear log" button. Warnings
  logged before the API is up wait in the App and are sent as soon as it
  answers. If the API or its database can't be reached for 5 minutes (or the
  App stops with entries unsent) they are written to the Windows Event Log
  (Application) on the server instead, so they still aren't lost. Entries
  older than 30 days are removed daily (see `AppLog` under Configuration).
  Only administrators can read or clear it.
- **Search for guests**: Admin > Settings > "Let guests use Search" (on by
  default). Turned off, visitors who aren't signed in lose the Search box and
  links, are asked to sign in if they open the Search page, and the API
  refuses their searches too; members search as usual.
- **Traffic**: the recent page requests, each with its time, member, guest or
  bot classification (bots are recognised by their user agent), IP address,
  user agent, method and path, referrer, response status and time taken. A
  Visitors view rolls them up per visitor (requests, errors, first and last
  seen, and whether "Who's online" is counting them), with totals, the busiest
  paths, addresses and user agents, filters by classification, status, period
  and text, and a "Clear log" button. Only administrators can see it. It is
  kept in the App's memory only, for a limited number of requests and hours
  (see `Traffic` under Configuration), and query string values other than
  simple paging and sorting ones are hidden, so reset tokens, search words and
  the like are never recorded.
- **Announcements**: site-wide banners shown on every page, each with an
  active flag, sort order and optional start/end dates.
- Display settings: site name/title/logo, welcome message, threads-per-page,
  site-wide date/time display format, the forum's time zone, an optional
  centered footer disclaimer, and whether public registration is open.
- **Forum time zone**: every timestamp is stored in UTC and shown in the
  time zone chosen in the admin settings (daylight saving included).
  Admin-entered dates (announcement start/end, account locks) are typed in
  that zone too.
- **Password policy**: admin-set minimum length and required character
  classes (upper/lower case, digit, special character), applied to
  registrations, admin-created accounts, password changes and resets, plus a
  one-click "force password reset for all users".
- User management: create accounts, role changes, custom titles, email
  changes, timed or indefinite account locks, "must change password on next
  login", and account anonymization.
- **Email Users**: admins email all members, one role or one member
  (maintenance notices, news, alerts), from their own address or the site's
  no-reply address, with a confirmation step showing the recipient count
  and From line, a "send a test to me" button, and a send log with
  progress and the reason for any email that couldn't be sent. Sending
  keeps under your host's hourly/daily email limits (set in Settings), a
  Sending activity chart shows every email the site has sent against those
  limits, and an email cut off by a restart can be resumed for the members
  who haven't had it. Members
  can turn these emails off on their profile; an "Important service alert"
  still reaches them.
- **Mods** page: lists every mod found on disk with its version and
  compatibility status, and lets an admin enable or disable it.

### Mods
- Mods are plain DLLs built against `MvcBB.ModKit` and dropped into a `Mods`
  folder next to the API's and App's build output — that's the entire
  installation step; core code never changes for a new mod.
- The API-side assembly (`IApiMod`) registers its own services and
  controllers, declares its version and the range of core versions it
  supports, and installs/upgrades its own database schema on startup only
  when its version changes.
- The App-side assembly (`IAppMod`) is a Razor Class Library contributing
  controllers, precompiled views and navbar links. A disabled or
  incompatible mod's pages and nav links are switched off without being
  removed.
- **View slots** (ModKit 1.1.0) let an App-side mod render its own view
  components into named places on core pages: under each post's author
  (`post.author`), at the foot of each post (`post.footer`), under the avatar
  on a profile (`profile.sidebar`), under Quick Links on the home page
  (`home.sidebar`), and in the page `<head>` for stylesheets (`layout.head`).
  Slot contexts carry every member and post id on the page, so a mod can load
  data for a whole thread in one call. A disabled mod's slots render nothing,
  and a failing one is logged and skipped. See `docs/ModKit-ViewSlots.md`.
- **Portal home page slots** let a mod add a widget to any column of the
  home page: `home.left`, `home.center.top` (above Latest Discussions),
  `home.center` (below it) and `home.right`. `home.sidebar` still works and
  still renders under Quick Links.
- **Alert slots** let a mod alert people the way core does for new PMs and
  open reports: an icon with a count badge in the navbar (`layout.navbar`)
  and a toast that stacks with core's report toast (`layout.toasts`). A
  mod can use them to alert Administrators to new activity.
- **Mod admin pages** (ModKit 1.3.0): an App-side mod lists its
  administration pages from `IAppMod.GetAdminItems()`, and core shows each
  one in all three admin entry points: a card on the Admin Dashboard, an item
  under "Mods" in the navbar's Admin dropdown, and a link under "Mods" in the
  admin sidebar. Administrators only, enabled mods only. The page itself is
  an action on the mod's own controller, which must carry
  `[Authorize(Roles = "Administrator")]`, and can use core's `_AdminLayout`.
  Mods use it for their settings and categories.
- A mod can embed static files (CSS, images) in its App-side DLL; they're
  served at `/_mods/{modId}/...` while the mod is enabled.

### Appearance
- A home icon at the start of the navbar menu returns to the home page.
- Light and dark theme, toggled from the navbar and remembered per-browser
  (no account setting), with no flash-of-wrong-theme on load.
- Footer shows the running app's version (read from the build's assembly
  version) next to the site name, plus the optional admin-set disclaimer.

### Security
- **Signed in by default**: every API endpoint requires an authenticated
  caller unless it's explicitly marked public (login, registration, password
  reset, the service token, and read-only browsing for guests).
- **Role-based admin actions**: management endpoints and pages are limited to
  Administrators (or Moderators where appropriate). The App's shared service
  token is read-only, so any change has to be made with the signed-in user's
  own token.
- **Separate token kinds**: user tokens and the App's service token are
  signed with different keys and audiences, with issuer/audience checks, so
  one can never be passed off as the other.
- **Session revocation**: a user's existing sessions end straight away when
  their password changes, their role changes or their account is locked.
  Every request re-checks the token against the account, both in the API and
  for the App's sign-in cookie.
- **Remember me tokens**: stored only as SHA-256 hashes, single-use and
  rotated on every renewal. A spent token turning up again (a copied
  cookie) revokes that whole sign-in. Signing out revokes that device's
  token; a password change or reset, lock, role change or anonymization
  revokes all of the member's.
- **BBCode XSS protection**: post content is HTML-encoded before BBCode is
  applied, and link/image URLs are limited to http(s), mailto and
  site-relative paths (no `javascript:`, `data:` and the like).
- **Safe uploads and deletes**: uploaded images are checked by their actual
  bytes (PNG/JPEG/GIF only) rather than the file name or content type, saved
  under a generated name, and only files the app itself created are ever
  deleted, so a crafted path can't reach anything outside the images folder.
- **Behind Cloudflare**: an admin setting that makes the site read visitor IP addresses from `CF-Connecting-IP` (only while on; falls back to the connection address if the header is missing or invalid).
- **Security headers**: Content-Security-Policy, X-Content-Type-Options,
  X-Frame-Options, Referrer-Policy and Permissions-Policy on the App
  (uploaded files included), and nosniff/no-framing headers on the API.
- Forced password change on next login, enforced on every page until done.

### Search engines
- **sitemap.xml**: a sitemap index listing `sitemap-pages.xml` (the home
  page, the board list, the team page and every board) and one
  `sitemap-threads-N.xml` per 5000 threads, each thread with its last
  activity as `lastmod`. Only what a guest can open is listed: private and
  inactive boards, and the threads in them, never appear. The lists are
  built from the API and reused for an hour, so a large forum costs one
  burst of API calls an hour, not one per crawler visit.
- **robots.txt**: lets the major search engines (Googlebot, Bingbot,
  Applebot, DuckDuckBot, Yahoo, Yandex, Baidu, Qwant) crawl the public pages,
  turns every other crawler away, keeps all of them out of the areas behind
  sign-in (admin, account, sign in and register, messages, notifications,
  moderation, reports, the API, and the actions for posting, editing and
  watching) and search results, and points to the sitemap. Addresses use
  the site's public address, taken from the request or the `Seo` settings.
- robots.txt is only a request, so those same areas are also sent with an
  `X-Robots-Tag: noindex, nofollow` header, which keeps them out of search
  results even from a crawler that ignores it.
- Both are served by the App itself, ahead of the static files, so a
  `robots.txt` or `sitemap.xml` left in `wwwroot` is ignored.

### Hosting
- The API's root URL is a bare status page showing whether it can reach its
  configured database (HTTP 200 when healthy, 503 when not).
- Real email delivery via SMTP once `Smtp:Host` is set; until then emails
  are written to the log instead.

### Connecting to the API over loopback

If the App and the API run on the same server but the App reaches the API
through its public HTTPS address (for example behind a CDN proxy), every call
pays for the round trip out and back. Set `Api:UseLoopback` to `true` in the
App's configuration (default `false`) to keep the `Api:BaseUrl` URL unchanged
but open the TCP connection to this machine instead. `Api:LoopbackAddress`
(default `127.0.0.1`) can name a different local or private IP.

Only the socket is redirected: the Host header, SNI and certificate validation
still use the `Api:BaseUrl` host name, so the API's certificate must be valid
for it, and the URL's port (443 by default) is used. If the local connect
fails a warning is logged and the App falls back to a normal connection.
Mods that call the API can use the same `LoopbackConnector` helper
(`MvcBB.Shared.Services`) and settings.

Server requirements: the API's HTTPS binding must accept connections on that
address. In IIS, a binding on "All Unassigned" `*:443` with the site's host
name and certificate covers 127.0.0.1; a binding to one specific IP does not
(set `Api:LoopbackAddress` to that IP). Host-name (SNI) bindings work as
normal. A hosts-file entry mapping the host name to 127.0.0.1 is a no-code
alternative but affects everything on the machine. A local connection rarely
needs a firewall rule.

To verify, set the log level of `MvcBB.ApiLoopback` to Debug and look for
"Connection to ... used local endpoint 127.0.0.1:443" (a warning means it fell
back), or compare `curl -w "%{time_total}\n" -o NUL https://api-host/` with
the same plus `--resolve api-host:443:127.0.0.1`.

## Projects

| Project | Purpose |
|---|---|
| `MvcBB.App` | Public MVC web app |
| `MvcBB.API` | Backend API (auth, business logic) |
| `MvcBB.Shared` | Shared models/DTOs/repository interfaces/services |
| `MvcBB.ModKit` | Contract and loader for drop-in mods |
| `MvcBB.API.InMemory` | In-memory repository implementation (default) |
| `MvcBB.API.SQL` | SQL Server repository implementation |
| `MvcBB.API.PostgreSql` | PostgreSQL repository implementation |

## Running locally

Both `MvcBB.App` and `MvcBB.API` need to run together — the App has no
direct database access and calls the API over HTTP. With the default
`InMemory` provider, no database setup is required; an admin account
(`admin` / `Admin123!`) is seeded automatically on first run.

### Configuration

- `MvcBB.API/appsettings.json`: `DataProvider` (`InMemory`, `Sql` or
  `PostgreSql`) and the matching connection string, `Jwt:SecretKey`, the
  `ApiClient` id/secret, `Cors:AllowedOrigins` (the App's URLs), and
  optional `Smtp` settings. `Smtp:FromEmail` is also the no-reply address
  admin emails are sent from.
- `Mods:SlowSlotMilliseconds` (App, default 300): a mod's view slot
  component that takes longer than this is logged as a warning (and so
  appears in Admin > Logs); faster ones are logged at Debug level only.
- `AdminEmail` (API): `BatchSize` (default 50) and `BatchDelaySeconds`
  (default 30) throttle admin emails, which go out in the background in
  batches with a pause between them. `AllowAdminFromAddress` (default
  `false`) decides what "from me" means. Off, the email is sent from
  `Smtp:FromEmail` as "*admin* via *site name*", with the admin's address as
  Reply-To. On, the admin's own address is the From. Only turn it on when
  your SMTP relay is allowed to send for the admins' email domains (SPF and
  DKIM set up for it), or receiving servers will reject the mail or mark it
  as spam under DMARC, which is near certain for Gmail or Outlook addresses.
- Host sending limits, for hosts that cap how many emails a site may send
  (e.g. 250 an hour): set "Host sending limit per hour" and "per day" in
  Admin > Settings, a little below your host's limits. Each one left at 0
  there falls back to `AdminEmail:MaxPerHour` / `AdminEmail:MaxPerDay` in the
  API's appsettings.json (default 0 = no limit), so Settings wins whenever
  it's set. The limits count every email the API sends (password resets,
  notifications and the rest), not just admin emails. Admin emails wait when
  they would go over, and 5% of each limit (at least 1) is kept back so a
  big admin email never uses it all up and stops password resets; other
  emails are never held up. The count is kept in memory and refilled from
  the send log's last 24 hours when the API starts, so a restart doesn't
  hand out the limit again. If the API runs on more than one server, each
  counts only its own emails, so divide the limits between them.
- `AdminEmail:SendLogRetentionDays` (API, default 30): how many days of the
  email send log (times and kinds of email only, no addresses or subjects)
  are kept for Sending activity. Older rows are deleted daily.
- `Search` (API): `MaxPage` (default 50, 1 to 10000; the last page of
  results that can be opened. A request beyond it isn't searched at all and
  gets a "narrow your search" message, so a crawler paging deep into a slow
  search can't tie the server up) and `TimeoutSeconds` (default 10, 1 to 600;
  how long the SQL Server or PostgreSQL database may spend on one search
  query. When it's exceeded the visitor sees a "search took too long, try
  narrowing your search" message instead of an error. The InMemory provider
  can't time out, but applies the page limit). The pager never offers more
  pages than `MaxPage`, and search results are always marked noindex and
  disallowed in robots.txt (see Search engines).
- `Notifications:RetentionDays` (API, default 90, at least 7): read
  notifications older than this are deleted daily. Unread ones are kept.
- `Jwt:TokenExpirationHours` (API, default 1) is how long a sign-in lasts
  without "Remember me" (or until the browser closes), and
  `Jwt:RefreshTokenExpirationDays` (API, default 30, 1 to 365) how long a
  remembered device stays signed in without a visit. Each visit after the
  access token runs out renews it for that long again.
- `MvcBB.App/appsettings.json`: `Api:BaseUrl`, the optional `Api:UseLoopback` and `Api:LoopbackAddress`, the matching `Api` client
  id/secret, optional `Turnstile` keys, and `Navigation:MaxModLinks` (how
  many mod links the navbar shows before the rest go into a "More" menu,
  default 3).
- `Api:UseLoopback` (App, default `false`) and `Api:LoopbackAddress`
  (default `127.0.0.1`): see "Connecting to the API over loopback" below.
- `AppLog` (App) controls what is reported to Admin > Logs: `Enabled` (default
  `true`), `MinimumLevel` (`Warning`, the default, `Error` or `Critical`),
  `MaxQueued` (default 500; when the API has been unreachable long enough to
  fill the queue the oldest entries are dropped), `SendEverySeconds` (default
  10) and `HoldForMinutes` (default 5: how long an entry waits for the API and
  its database before it is written to the Windows Event Log instead). The
  API's own `AppLog:RetentionDays` (default 30, 1 to 3650) is how long entries
  are kept. Messages and stack traces can contain paths and addresses, so
  treat the log as private. Writing to the Event Log only works on Windows;
  without permission to create the "MvcBB" event source it uses the
  ".NET Runtime" one.
- `Traffic` (App) controls the admin Traffic page's log: `Enabled` (default
  `true`), `MaxEntries` (default 5000, 100 to 20000) and `RetentionHours`
  (default 24, 1 to 168). The oldest requests are dropped once either limit
  is reached. The log is held in memory, so it empties when the App restarts
  (including an app pool recycle or idle shutdown), and each App instance has
  its own. It holds IP addresses and user agents, which count as personal
  data in many places, so mention it in your privacy notice, or turn it off.
- `Seo` (App) controls robots.txt and the sitemaps: `Enabled` (default
  `true`; off serves neither), `PublicBaseUrl` (the site's public address,
  such as `https://forum.example.com`; empty works it out from each
  request, which is right unless a proxy changes the host or scheme),
  `SitemapPageSize` (threads per thread sitemap, default 5000, 100 to
  50000), `SitemapCacheMinutes` (default 60), `AllowedBots` (the crawlers
  robots.txt lets in; every other one is disallowed) and `ExtraDisallowPaths`
  (more paths to disallow and mark noindex, such as a mod's pages).
- `Redirects` (App) controls the admin-managed redirects: `Enabled` (default
  `true`; off applies none, though the rules can still be edited),
  `CacheMinutes` (default 5, 1 to 1440; how long the rules are reused before
  being fetched from the API again. A change made in Admin > Redirects takes
  effect straight away on that App, so this only matters for a second App
  instance or edits made directly in the database), `RecordHits` (default
  `true`; counts how often each redirect is used) and `HitReportSeconds`
  (default 60, 10 to 3600; how often the counts are sent to the API, and
  again when the App shuts down. They're held in memory until then, so a
  crash can lose a minute's worth).
- `DataProtection:KeysPath` (App, default `App_Data/DataProtection-Keys`):
  the folder for the keys that encrypt sign-in cookies, relative to the App's
  folder or absolute. It must be writable by the App, kept across deployments
  and never served to the web. Deleting it signs everyone out. On Windows the
  key files are encrypted for that machine, so moving to another server also
  signs everyone out once. Elsewhere they're stored unencrypted, so restrict
  who can read the folder. If the App runs on more than one server, they
  need to share these keys, which this setting alone covers only where the
  files aren't machine-encrypted.
- For SQL Server or PostgreSQL, deploy the schema first with the
  `install.ps1` script in `Database/SQL` or `Database/PostGresSql`.

Change the placeholder JWT key and client secret before deploying anywhere
public.

## Release history

### v1.6.5

Fixes:

- **A 503 from the API no longer breaks every page.** The layout reads the
  display settings (site name, logo, time zone and so on) and the list of
  enabled mods from the API on every page. When the API answered 503 or timed
  out (for example while it was starting up or its app pool was recycling),
  that turned into an unhandled exception and an error page for every
  visitor. The App now keeps the last display settings and enabled-mod list it
  loaded successfully and uses them while the API is unavailable, falling back
  to the default settings and no mods if it has nothing yet, and logs a
  warning instead of an error. The next request asks the API again, so the
  site recovers by itself once the API is back.

Upgrading from v1.6.4: deploy the new App build. No API, database or
configuration changes are required.

### v1.6.4

Changes:

- **Missing boards no longer log an error.** The lazily loaded "recent
  threads" panel on the board listing asks the API for a board's threads.
  When that board doesn't exist or isn't visible to the visitor (deleted,
  a stale link, or a bot probing ids), the API correctly answers 404, but the
  App turned that into an unhandled exception and logged an error. The App
  now treats it as "not found" and returns a plain 404 for that request,
  matching how a missing thread is handled. Other API failures are still
  reported as errors. Covered by new unit tests.

Upgrading from v1.6.3: deploy the new App build. No API, database or
configuration changes are required.

### v1.6.3

Changes:

- **Optional loopback connection to the API.** When the App and the API run on
  the same server but the App reaches the API through its public address (for
  example behind a CDN proxy), every call pays for the round trip out and
  back, often 100 ms or more. Set `Api:UseLoopback` to `true` in the App's
  configuration (default `false`, so nothing changes unless you turn it on) to
  open the TCP connection to this machine instead; `Api:LoopbackAddress`
  (default `127.0.0.1`) can name a different local IP. The URL, Host header,
  SNI and certificate validation are unchanged, and if the local connect
  fails a warning is logged and a normal connection is made. Mods that call
  the API can use the same `LoopbackConnector` helper (`MvcBB.Shared.Services`)
  and settings. See "Connecting to the API over loopback" above for the IIS
  binding requirements and how to verify.

Upgrading from v1.6.2: deploy the new API and App builds (including
`MvcBB.Shared.dll` and `MvcBB.ModKit.dll`). No database changes are required. Mods keep working with the loopback setting off, and
a mod can now declare the minimum MvcBB version it needs
(`IApiMod.MinAppVersion`, optional, ModKit 1.4.0); upgrade core first for
mods that do. The API marks a mod Incompatible if either its ModKit range
(`MinCoreVersion`/`MaxCoreVersion`, compared with the ModKit version) or its
`MinAppVersion` (compared with MvcBB.API's version) isn't met, and logs which
one failed. ModKit moves to 1.4.0 (additive; existing mods load unchanged).

### v1.6.2

Fixes:

- **A thread that doesn't exist now gets a proper "not found" page.** Opening
  a discussion that was deleted, merged or never existed (an old link, or a
  search-engine crawler) used to log an error with a stack trace on every
  request and bounce the visitor to the forum index with a generic "failed to
  load" message. It now answers HTTP 404 with a "Discussion not found" page,
  which also tells crawlers to drop the address, and logs a single
  Information-level line that Admin > Logs doesn't keep. Other failures
  loading a thread are still logged as errors.

Upgrading from v1.6.1: deploy the new App build. No database, configuration
or API changes are required (the API's version number only moves to keep the
two in step); mods don't need rebuilding, and ModKit is unchanged at 1.3.0.

### v1.6.1

Fixes:

- **Admin > Logs no longer fills up with mod slot timings.** A mod's view
  slot component taking more than 50 ms was logged as a warning, which
  v1.6.0's database log stored, so busy sites collected dozens of them an
  hour. The threshold is now 300 ms and can be changed with
  `Mods:SlowSlotMilliseconds` in the App's appsettings.json (milliseconds,
  default 300; a missing or non-positive value means 300). Calls over it are
  still logged as a warning naming the mod, slot and time; faster ones are
  logged at Debug level, which the log page doesn't keep.
- **A failed watcher notification no longer turns a reply into an error.**
  After a reply is saved, each member watching the thread is sent a private
  message and/or an email. If one of those failed (a bad address, an SMTP
  connection or login problem, a sending limit), the whole request returned
  "An internal server error occurred" even though the reply had already been
  posted, so the poster saw an error and could post it again. Each watcher is
  now notified on its own: a failure is logged as an error naming the member
  and thread, and the reply and the other watchers are unaffected.
- **A dropped connection to the API no longer breaks the thread page.** The
  App loads the smilies on every thread page, and a reset connection
  ("An existing connection was forcibly closed by the remote host") made the
  whole page fail. The App now recycles its API connections regularly,
  retries a read once if the connection is reset, and if the smilies still
  can't be loaded it shows the last set it had (or none) and logs a warning
  instead of an error page.

Upgrading from v1.6.0: deploy the new builds of the App and the API (the
watcher fix is in the API). No database changes and no configuration changes
are required; mods don't need rebuilding, and ModKit is unchanged at 1.3.0.

### v1.6.0

New:

- **Admin > Logs** keeps the site's warnings and errors in the database, so an
  administrator can read them without access to the server's console or
  files. The App reports every warning, error and critical message it logs
  (including the ones at startup, such as the warning that the cookie key
  folder `App_Data/DataProtection-Keys` isn't writable) to the API, which
  stores them in a new `AppLogs` table (`app_logs` on PostgreSQL). Entries
  logged before the API is up wait in the App and go as soon as it answers.
  If the API, or the database behind it, hasn't taken an entry after 5
  minutes, or the App stops with entries unsent, the App writes them to the
  Windows Event Log (Application) instead. The page filters by level, shows
  the newest first with exceptions expandable, and has a Clear log button. It
  is on the Admin Dashboard, the navbar's Admin menu and the admin sidebar.
  The API removes entries older than 30 days each day. New settings: `AppLog`
  in the App's appsettings.json (`Enabled`, `MinimumLevel`, `MaxQueued`,
  `SendEverySeconds`, `HoldForMinutes`) and `AppLog:RetentionDays` in the
  API's.
- **Let guests use Search** on Admin > Settings (on by default, so nothing
  changes until you turn it off). Off, visitors who aren't signed in no longer
  see the Search box or links, are asked to sign in if they open the Search
  page, and the API refuses their searches as well (so it can't be reached
  around the App). Signed-in members can always search.

Fixes:

- **Search now knows who is signed in.** The App's search request didn't carry
  the member's own sign-in to the API, so the API treated every search as a
  guest's: members' searches left out private boards. They are now searched
  for signed-in members (and still not for guests).

Upgrading from v1.5.2: run `install.ps1` for your database (or
`Upgrades/v1.6.0.sql` followed by the recreated `usp_AppLog_*` and
`usp_DisplaySettings_Get`/`usp_DisplaySettings_Update` procedures, or the
`fn_app_log_*` and `sp_app_log_*` functions and `sp_display_settings_update`
on PostgreSQL) before or together with deploying the new build of the App and
API, which must be upgraded together. The upgrade adds one table and one
column, and running it again is safe. No configuration changes are required:
without the new `AppLog` sections the defaults above apply. Mods don't need
rebuilding; ModKit is unchanged at 1.3.0.

### v1.5.2

Improvements:

- **Sites behind Cloudflare** can now say so on Admin > Settings ("Site is
  behind Cloudflare"). When on, the visitor's own IP address is read from the
  `CF-Connecting-IP` header instead of the connection's address, which behind
  Cloudflare is always one of its proxies. The Traffic page, "Who's online",
  sign-in and session records and Turnstile checks all use the one address, so
  an address taken from them is the visitor's, not Cloudflare's. The header is
  only trusted while the setting is on, and a missing, repeated or invalid
  header falls back to the connection's address. The setting is off by
  default, and with it off nothing changes. Only turn it on if every request
  really arrives through Cloudflare. The App picks up a change within a minute
  (immediately on the server where it is saved).

Fixes:

- **Notifications** now show smilies in the excerpt of the post or message as
  images instead of their text codes (BBCode is still removed from the
  excerpt, and a spoiler's text stays hidden).

Upgrading from v1.5.1: run `install.ps1` for your database (or
`Upgrades/v1.5.2.sql` followed by the recreated `usp_DisplaySettings_Get` and
`usp_DisplaySettings_Update`, or `sp_display_settings_update` on PostgreSQL)
before or together with deploying the new build of the App and API, which must
be upgraded together. The upgrade adds one column, off by default; running it
again is safe. No configuration changes. Mods don't need rebuilding; ModKit is
unchanged at 1.3.0.

### v1.5.1

Fixes:

- **Thread view counts** were bumped every time a thread was fetched, so each
  page turned, refresh, and visit to the reply or edit page counted as a view,
  as did search-engine crawlers, and two simultaneous views could lose a
  count. A view is now counted once per visit to a discussion's first page
  (including a member opening it at their first unread post), never when
  paging on, jumping to a post or opening the last page, and never for
  bots and crawlers. The count is a single atomic `ViewCount + 1` update
  through a new `POST api/threads/{id}/view` endpoint. `GET api/threads/{id}`
  no longer counts.

- **Discussion, board and member totals could be wrong.** A discussion's stored
  post count, its number of participants, and the last-post time and author,
  and each board's discussion and post counts and last post, drifted from the
  real data, especially in a forum loaded from a bulk import (every
  discussion's post count was one short, and the participant count was never
  filled in). A discussion's post count is now every post in it, the opening
  post included, so a new discussion has 1 post and 0 replies, and the board
  totals add up from the discussions. The upgrade recounts all of these from
  the posts; a discussion that has no posts at all is set to 0.

Improvements:

- **Manage Smilies** (admin) can now be searched by code or description
  (case-insensitive), is listed alphabetically by description instead of by
  Order, and is paginated 25 to a page with the search kept across pages. Edit
  and delete return to the same page of the list. It is served by a new
  `GET api/bbcode/smilies/page` endpoint (administrators only) backed by
  `usp_Smilie_GetPage` / `fn_smilie_get_page` and their `...Count` partners,
  which `install.ps1` creates; there are no table changes. The Order value is
  unchanged and still decides which 12 smilies show as buttons on the post
  editor toolbar, and the help text on the add and edit pages now says so.

Performance:

- **Pages of a long discussion load faster.** The "Posts: n" shown beside each
  post used to be counted on every page view by scanning each author's whole
  post history, which cost more the more prolific the authors were. It is now
  a running total kept on the member (`Users.PostCount` /
  `users.post_count`: posts that are not soft-deleted), updated when a post is
  added, deleted, restored or removed with its thread. On a copy of a
  66,000-post discussion the database time for a middle page fell from about
  16 ms to 2 ms, with identical results. The members list's sort by posts and
  the new-member post threshold read the same total.
- **Discussions started** is likewise a running total kept on the member
  (`Users.ThreadCount` / `users.thread_count`, updated when a discussion is
  created or deleted), so the members list's sort by threads and a member's
  thread count no longer count every member's discussions each time.
- **A member's recent posts (their profile page) load faster.** The newest
  posts are found first, from a new `(author, date)` index on posts, and only
  those are built up for display, where before every post the member had ever
  made was assembled and sorted. On a copy of a forum with a member of 25,000
  posts the database time fell from about 100 ms to about 20 ms on SQL Server
  (17,000 page reads to 300) and from 68 ms to under 1 ms on PostgreSQL.
- **PostgreSQL:** searching inside posts uses a trigram index (the `pg_trgm`
  extension, which `install.ps1` enables; it needs no superuser) on the post
  text. A search for a word that few posts contain went from about 250 ms to
  about 1 ms on 230,000 posts; a very common word, or one under three
  characters, still reads every post, as before. Pages deep into a very long
  discussion no longer sort the whole discussion (90 ms to 10 ms for a page
  near the end of a 66,000-post thread), through a `(thread, date, id)` index
  that replaces the old `(thread, date)` one. The new indexes take a few
  seconds to build on a large forum and the text index adds roughly the size
  of the posts table (62 MB for 65 MB of posts here).
- **SQL Server: searching inside posts uses a full-text index when the server has
  one.** `install.ps1` creates a full-text catalog and index on the post text
  if the SQL Server Full-Text Search feature is installed (it is not on LocalDB
  or Express without Advanced Services, and may not be on shared hosting; there
  it prints a note and searching stays as before). The index builds in the
  background, and searches use the old method until its first build finishes.
  On a copy of a forum with 230,000 posts, a search for a word few posts use
  went from about 4.7 seconds to about 40 ms, and a two-word search from 2.3
  seconds to about 80 ms. A word that more than 10,000 posts contain, or a
  search of under three characters or containing anything but letters, digits
  and spaces, still uses the old method. Because full-text matches whole words
  and word beginnings, a search no longer finds text in the middle of a word
  ('welc' finds "welcome" but 'elcom' does not, and 'red car' no longer
  finds "hundred cars"), where it is used. Posts by a member whose username matches are still
  found.

Upgrading from v1.5.0: run `install.ps1` for your database (or
`Upgrades/v1.5.1.sql` followed by the recreated views and procedures) before
or together with deploying the new build of the App and API, which must be
upgraded together. The upgrade adds the `PostCount` and `ThreadCount` columns, counts every
member's posts and discussions, recounts the totals stored on discussions and
boards, and adds the new post indexes (on PostgreSQL, enables `pg_trgm`; on SQL Server,
creates the full-text index if the feature is installed),
which takes from a few seconds to a minute on a large forum; running it again
is safe and only corrects totals that are wrong. Posts added or removed
without going through the stored procedures (a data import, say) leave the
totals out of date until `install.ps1` is run again. Existing view counts are
kept and there are no configuration changes. Copy the whole publish output when
deploying. Mods don't need rebuilding; ModKit is unchanged at 1.3.0.

### v1.5.0

New features:

- **Admin > Redirects** manages URL redirects: a source address (optionally
  with a query string) sent to a target page on the site with a 301 or 302,
  with `{name}` placeholders carried from source to target, for example
  `/thread.php?threadid={threadId}` to `Threads/Details/{threadId}`. Rules can
  be switched off, show how often they're used, and are refused when the
  target isn't a path on the site (no open redirects) or would loop. It's
  linked from the Admin Dashboard, the navbar's Admin menu and the admin
  sidebar. The App applies the rules before routing, so an old address never
  reaches a 404 page, except under /Admin, /Redirects and /Account/Login.
  Loops are found by following each rule from its own source with every
  placeholder set to 1, so one that only certain values cause isn't caught. To redirect an old link that only knows a post, use the existing
  `Threads/GoToPost` action, which opens the right page of the discussion
  scrolled to that post (and shows a message if the post is gone): source
  `/thread.php?postid={postId:int}`, target `Threads/GoToPost?postId={postId}`.
- **Search is limited so it can't stall the site.** Results stop at page 50
  (`Search:MaxPage`) and a single search query is abandoned after 10 seconds
  (`Search:TimeoutSeconds`), on both SQL Server and PostgreSQL. A visitor who
  goes past the limit or hits the timeout gets a friendly "narrow your
  search" message rather than a slow page or an error; a request beyond the
  last page doesn't touch the database. Crawlers were found paging hundreds of
  pages deep into slow searches. Search pages were already noindex (the
  `X-Robots-Tag` header) and disallowed in robots.txt; their page links are
  now also `rel="nofollow"`.
- **Post search is faster on SQL Server.** The post search procedures
  (`usp_Search_Posts`, `usp_Search_PostsCount`) and PostgreSQL functions
  (`fn_search_posts`, `fn_search_posts_count`) were rewritten to filter and
  page against the base tables and only then join the post details for the
  rows shown. On a copy of a forum with 231,800 posts, SQL Server post search
  was about 3x faster for counts and deep pages, with identical results apart
  from an Id tiebreaker that orders posts with equal timestamps consistently;
  PostgreSQL barely changes.

Upgrading from v1.4.5: the database needs one new table and the search
procedures and functions were rewritten, so run `install.ps1` again first (it
adds only what is missing, drops and recreates the procedures, functions and
views, and doesn't touch existing data):
`Database/SQL/install.ps1` for SQL Server (it creates `dbo.Redirects` and the
`usp_Redirect_*` procedures, via `Tables/31_Redirects.sql` and
`Upgrades/v1.5.0.sql`) or `Database/PostGresSql/install.ps1` for PostgreSQL
(`public.redirects` and the `fn_redirect_*` and `sp_redirect_*` functions and
procedures, via `Tables/31_redirects.sql` and `Upgrades/v1.5.0.sql`). The same
run applies the rewritten search procedures and functions; there are no other
schema changes. The InMemory provider needs nothing. Then deploy the new build of the API and the
App, copying the whole publish output (the `.gz` and `.br` copies of the
static files included); deploy the API first, as the App asks it for the
rules. No configuration changes are required: without a `Redirects` section
in the App's appsettings.json the defaults apply, and a new install starts
with no redirects. Likewise without a `Search` section in the API's
appsettings.json the defaults apply (`Search:MaxPage` 50,
`Search:TimeoutSeconds` 10). Keep `App_Data/DataProtection-Keys` in place. Mods don't
need rebuilding; ModKit is unchanged at 1.3.0.

### v1.4.5

New features:

- **sitemap.xml and robots.txt** are generated by the App. The sitemap is an
  index of `sitemap-pages.xml` and `sitemap-threads-N.xml` files (5000
  threads each by default) with each thread's last activity as `lastmod`,
  listing only public boards and threads, and cached for an hour. The
  robots.txt allows the major search engines, disallows every other
  crawler, keeps all of them out of the areas behind sign-in and points to
  the sitemap. Those areas also send `X-Robots-Tag: noindex, nofollow`.
  Which crawlers are allowed, the cache time, the sitemap size and the
  site's public address are configurable under `Seo` (see Configuration).

Upgrading from v1.4.4: deploy the new build of the App and API, copying the
whole publish output (the `.gz` and `.br` copies of the static files
included). There are no database changes, so `install.ps1` doesn't need to be
run again, and no configuration changes are required: without a `Seo` section
in the App's appsettings.json the defaults apply. A `robots.txt` or
`sitemap.xml` already on the server in `wwwroot` is ignored, but delete it
anyway to avoid confusion. If the site is behind a proxy that rewrites the
host or scheme, set `Seo:PublicBaseUrl`. Keep `App_Data/DataProtection-Keys`
in place. Mods don't need rebuilding; ModKit is unchanged at 1.3.0.

### v1.4.4

New features:

- **Admin > Traffic** shows the recent requests behind the "Who's online"
  numbers: IP address, user agent, member/guest/bot classification, method
  and path, referrer, response status, time taken and last seen, as a list of
  requests or rolled up per visitor, with filters and a search. It's linked
  from the Admin Dashboard, the navbar's Admin menu and the admin sidebar.
  The log is kept in the App's memory only, 5000 requests and 24 hours at
  most by default (see `Traffic` under Configuration).

Upgrading from v1.4.3: deploy the new build of the App and API, copying the
whole publish output (the `.gz` and `.br` copies of the static files
included). There are no database changes, so `install.ps1` doesn't need to be
run again, and no configuration changes are required: without a `Traffic`
section in the App's appsettings.json the defaults apply. Keep
`App_Data/DataProtection-Keys` in place. Mods don't need rebuilding; ModKit
is unchanged at 1.3.0.

### v1.4.3

Fixes:

- **Everyone was signed out when the App restarted**, "Remember me" or not,
  on hosts (typically IIS shared hosting) where ASP.NET Core can only keep
  its cookie encryption keys in memory. An app pool recycle or idle shutdown
  was enough. The App now keeps the keys in `App_Data/DataProtection-Keys`
  (see `DataProtection:KeysPath` under Configuration).
- **An abandoned page load could end a remembered sign-in.** If the browser
  gave up on a request while the App was renewing the session, the old
  refresh token could be spent without the new one being kept. The renewal
  now always finishes.
- **A sign-in cookie must now match its API token.** The App asked the API
  only whether the token inside the cookie was still good, so someone holding
  the cookie encryption keys could have paired a genuine token with another
  member's name or a higher role, opening pages the App guards itself. A
  cookie whose user id, username or role differs from its token's is now
  signed out.
- **A sign-in now counts only once the API has accepted it.** When the API
  couldn't be reached, or answered a session check with a server error, the
  cookie was trusted unchecked. The App now treats that request as a guest's
  and keeps the cookie, so the member is signed in again as soon as the API
  answers.

Upgrading from v1.4.2: deploy the new build of the App and API. There are no
database changes, so `install.ps1` doesn't need to be run again, and no
configuration changes are required. The App's account needs write access to
its `App_Data` folder (the App logs a warning at startup if it can't write
the keys), and later deployments must leave `App_Data/DataProtection-Keys`
in place. Everyone has to log in once more after this upgrade. If your API
appsettings.json predates v1.4.1, check `Jwt:RefreshTokenExpirationDays`: it
used to be set to 7. Mods don't need rebuilding; ModKit is unchanged at
1.3.0.

### v1.4.2

New features:

- **Likes update in place.** Liking or unliking a post updates its button
  and the discussion's like total without reloading the page. If the
  member's session has ended they're sent to the login page, and any other
  failure is shown under the post's header. Without JavaScript the button
  posts the form and reloads the page, as before.
- **Home icon.** The navbar menu now starts with a home icon linking to the
  home page, for anyone who doesn't realize the logo does too. In the
  collapsed menu on a phone it's labelled "Home".

Fixes:

- **Logging in went to the home page** instead of back to the page that
  asked the member to log in. The login page now keeps the return address,
  including after a mistyped password, and someone already signed in who
  opens such a link goes straight to it. Only addresses on this site are
  followed.
- **Signed-out form posts** (a reply or a vote sent after the session
  ended, say) now return the member to the page the form was on once
  they've logged in, rather than to an address that only accepts the form,
  or to the home page if the browser doesn't say which page that was.

Upgrading from v1.4.1: deploy the new build of the App and API, including
the App's `wwwroot` folder. There are no database changes, so `install.ps1`
doesn't need to be run again, and no configuration changes. Mods don't need
rebuilding; ModKit is unchanged at 1.3.0.

### v1.4.1

New features:

- **Remember me.** The login page has a "Remember me" tick box. Ticked, the
  member gets a persistent sign-in cookie and stays signed in on that device
  until they sign out or haven't visited for `Jwt:RefreshTokenExpirationDays`
  (default 30). When their short-lived access token is about to run out,
  the App quietly swaps a refresh token for a new pair at the API, so
  nothing interrupts them. Unticked, the cookie now lasts only for the
  browser session (and at most `Jwt:TokenExpirationHours`, as before).
- **Refresh tokens are kept safe.** The API stores only a SHA-256 hash of
  each one. They're single-use: every renewal spends the token and issues a
  new one, and a spent token presented again (someone copied the cookie)
  revokes that whole sign-in. Each token also records the account's
  session stamp, so a lock, role change, anonymization or password change
  still ends a remembered session immediately, exactly as it does any
  other. Signing out revokes that device's tokens; changing or resetting the
  password, locking, changing the role or anonymizing revokes all of the
  member's (a member changing their own password stays signed in on the
  device they changed it on). Expired tokens, and spent ones after a week,
  are deleted daily.
- New API endpoints: `POST api/users/refresh` and `POST api/users/logout`.
  `POST api/users/login` takes `RememberMe` and, when it's set, returns
  `RefreshToken` and `RefreshTokenExpiresAt`.
- **Who's online.** A "Who's Online" card at the bottom of the home page's
  centre column counts the members, guests and bots that loaded a page in
  the last 15 minutes. Bots (search engines, link previewers and scripts)
  are recognised by their user agent and listed by name, so they don't
  inflate the guest count. Admin > Settings turns the card off and sets the
  window (1 to 60 minutes). The App keeps these counts in memory, so they
  start from zero after a restart, and a site running several App
  instances shows each instance's own visitors. Guests are told apart by
  IP address and browser, without a cookie; behind a reverse proxy, forward
  the client's IP address or guests on different browsers of the same kind
  may count as one.

Fixes:

- **Admin > Settings wouldn't save with "Server local time".** Leaving the
  time zone on its blank "Server local time" option made the form fail
  with "The Time Zone field is required". Blank is now accepted again.
- **PostgreSQL install**: `install.ps1` stopped with a syntax error at
  `fn_post_get_thread_location` (added for discussion paging in v1.4.0),
  because PostgreSQL won't accept `position` as an output column name in a
  PL/pgSQL function. The column is now `post_position`, so the v1.4.0
  paging functions and everything after them in the install now get
  created.

Upgrading from v1.4.0: deploy the new build of the App and API (mods don't
need rebuilding; ModKit is unchanged at 1.3.0), then re-run `install.ps1`
for your database. `Upgrades/v1.4.1.sql` (and `Tables/30_RefreshTokens.sql`
/ `30_refresh_tokens.sql`) creates the new `RefreshTokens` /
`refresh_tokens` table and adds the two Who's online settings columns to
`DisplaySettings` / `display_settings` (the card is on, with a 15 minute
window, until an admin changes it), and the new `usp_RefreshToken_*` /
`fn_refresh_token_*` and `sp_refresh_token_*` procedures and functions are
created with the rest. No existing rows change. In the API's
appsettings.json, `Jwt:RefreshTokenExpirationDays` (previously unused) now
sets how long a remembered sign-in lasts; it defaults to 30. Existing
sign-ins carry on as they are, and members only get "Remember me" the next
time they log in with it ticked.

### v1.4.0

New features:

- **Birthdays on profiles.** Members can add their birthday on their
  profile: day and month, with the year optional for anyone who'd rather
  not show their age. It shows in the profile's details card. Clearing all
  three removes it. Anonymizing an account removes it too. Mods can read it
  (a mod can show members' birthdays each year).
- **Mod admin pages.** A mod can list its administration pages from
  `IAppMod.GetAdminItems()` (ModKit 1.3.0), and core shows each one as a card
  on the Admin Dashboard, under "Mods" in the navbar's Admin dropdown and
  under "Mods" in the admin sidebar, for enabled mods only. Existing mods
  load and run unchanged.
- **"More" menu for mod links.** Once enabled mods add more navbar links than
  `Navigation:MaxModLinks` (App appsettings.json, default 3), the extra ones
  move into a "More" menu, so the navbar doesn't outgrow the page.
- **Spoiler tag.** `[spoiler]...[/spoiler]` and `[spoiler=Title]...[/spoiler]`,
  with a toolbar button. Closed until clicked, and hidden in plain-text
  summaries.
- **Draft autosave.** New discussions, replies and post edits are saved in
  the browser while being written and offered back if the post never made
  it (closed tab, expired session, an error). Deleted once the post is
  saved.
- **@mentions.** `@Name` / `@"Some Name"`, with member suggestions in the
  editor. Mentions of real members link to their profiles and notify them.
- **Notification centre.** A navbar bell and a Notifications page bringing
  together replies, mentions, quotes, likes, private messages and moderation
  decisions, with an unread count. Watching a thread by PM or email works as
  before, alongside it.
- **Paged discussions.** Threads now show "Posts per page" posts at a time
  (Admin > Settings, default 20) instead of every post at once, which made
  very long discussions slow to open (tens of seconds, or minutes, for
  threads with tens of thousands of posts) and produced huge pages. Only the
  posts on the page are read from the database. Links to a post, the
  last-post links, jump to first unread and notifications all open the right
  page. `GET api/posts/thread/{id}/page` is the new endpoint;
  `GET api/posts/thread/{id}` still returns every post, for anything that
  relied on it.
- **Moderation queue and log.** A new Moderation page (Admin Dashboard card,
  navbar Admin dropdown, admin sidebar; a navbar link and badge for
  moderators) with three tabs: the queue of held posts to approve or turn
  down, the moderation log of every moderator action, and (administrators
  only) the setting to hold new members' first posts, off by default.

Fixes and changes:

- **Quick Links**: the home page's Quick Links card now lists every enabled
  mod's links too, after core's own (all of them, even those in the navbar's
  "More" menu).
- **Profile errors**: when the API refused a profile change with a plain
  message (for example "Username is already taken"), the page showed
  "Failed to update profile" instead. It now shows the API's message. A
  profile form the App itself rejects now says why, too.
- **Reply errors**: when the API refuses a reply (for example because the
  thread was locked meanwhile), the page now shows why.
- After posting a reply, the page now opens at the new post.
- **Deleting a thread** failed on SQL Server and PostgreSQL for any thread
  with posts (a foreign key error), after already taking one off the board's
  thread count. It now deletes the thread with its posts, likes, poll,
  watchers and notifications in one transaction, unlinks quotes of its posts
  elsewhere, and only then lowers the board's thread and post counts.

Upgrading from v1.3.1: deploy the new build of the App and API (and rebuild
any mods; ModKit is now 1.3.0), then re-run `install.ps1` for your database.
`Upgrades/v1.4.0.sql` adds `Users.BirthDay`, `BirthMonth` and `BirthYear` /
`users.birth_day`, `birth_month` and `birth_year` (empty for existing
members), and the user procedures are recreated with them. It also adds the
Spoiler row to an already-seeded BBCode tag list and
`DisplaySettings.PostsPerPage` / `display_settings.posts_per_page` (20). The new tables
(`Notifications`, `ModerationQueue`, `ModerationLog`, `ModerationSettings` /
`notifications`, `moderation_queue`, `moderation_log`,
`moderation_settings`) are created by their `Tables/` scripts, and
moderation settings are seeded with holding switched off, so nothing changes
for members until an administrator turns it on. Existing rows aren't
touched. Optionally set `Navigation:MaxModLinks` in the App's
appsettings.json and `Notifications:RetentionDays` in the API's.

### v1.3.1

New features:

- **First unread post.** Discussions remember how far each signed-in member
  has read, saved as posts scroll into view. On the next visit, posts added
  since then get a "New" badge and an accent stripe, and the page opens at
  the first of them. A new profile setting, "Open discussions at my first
  unread post" (on by default), turns the jump off; the page then opens at
  the top with a "Jump to first unread" button instead. A member's own posts
  are never marked unread, and nothing is marked on a first visit. New API
  endpoint: `PUT api/threads/{id}/read`.
- **Back to top.** Every page gets a floating button that appears once the
  page has scrolled down.
- **Alert slots for mods.** Two new ModKit view slots, `layout.navbar` (an
  icon with a count badge in the navbar) and `layout.toasts` (a toast that
  stacks with core's open-reports toast), so a mod can alert people the way
  core does for new PMs and open reports. Both render for signed-in members
  only. See `docs/ModKit-ViewSlots.md`, section 7.2. Existing mods load and
  run unchanged.

Fixes and changes:

- **Admin menus**: the navbar's Admin dropdown now has Sending activity, and
  the admin Dashboard has a Mods card.
- **Sending activity chart**: axis labels are larger and use the page's own
  text colour, so they're readable in the dark scheme, and the grid lines
  show up better there. The vertical axis has five steps instead of four.
- **Dark scheme toasts**: the new-PM and open-reports toasts (and any a mod
  adds) were a light panel with light text in the dark scheme. They now use
  the dark scheme's colours.

Upgrading from v1.3.0: deploy the new build of the App and API (and
rebuild any mods; ModKit is now 1.2.0), then re-run `install.ps1` for your
database. It creates the new `ThreadReads` / `thread_reads` table and its
procedures, and `Upgrades/v1.3.1.sql` adds `Users.AutoJumpToUnread` /
`users.auto_jump_to_unread` (on for existing members). Existing rows
aren't touched. No settings changes.

### v1.3.0

New features:

- **Failed recipients.** An admin email's details page lists the members it
  couldn't be sent to, with the reason for each (the mail server's message)
  and when it happened, instead of pointing at the API log.
- **Host sending limits.** For hosts that cap how many emails a site may
  send (e.g. 250 an hour), set "Host sending limit per hour" and "per day"
  in Admin > Settings, or `AdminEmail:MaxPerHour` / `AdminEmail:MaxPerDay`
  in the API's appsettings.json (Settings wins when set). Every email the
  site sends counts, but only admin emails wait for them, and 5% of each
  limit (at least 1) is kept back for password resets and other site
  emails. A waiting email's details page shows when sending carries on. The
  confirmation step shows the last hour's usage and, for a large email, how
  many can go now and roughly how long the rest will take, counting what's
  already been sent recently.
- **Resume interrupted emails.** Each member an email reaches is recorded.
  An email cut off by an API restart is still marked *Interrupted* and isn't
  restarted on its own, but its details page now has a "Resume sending"
  button that sends it only to the members who haven't had it yet,
  retrying any it failed for. Who that is gets worked out again when it
  resumes: members who joined since are included, and members who opted
  out since are left out (unless it's an important alert).
- **Sending activity** (Admin > Email Users > Sending activity). A chart of
  every email the site has sent over the last 24 hours, 7 days or 30 days,
  coloured by kind (Email Users, notifications, password resets,
  registration, other), with the host limit drawn across it as a ruler and
  a dotted line where admin emails stop. Bars over the limit are shown in
  red, and the 24-hour view adds a rolling 60-minute line, since hosts
  usually count any 60 minutes rather than clock hours. Above it, bars show
  how much of the hourly and daily limit is used and how many admin emails
  could go now, or when the next one can. The admin Dashboard's Email Users
  card shows the last hour's usage. Each send is logged with just its time
  and kind (no addresses or subjects) and kept for
  `AdminEmail:SendLogRetentionDays` (default 30). After an API restart the
  sending limits pick up from this log.
- New API endpoints: `api/admin-emails/{id}/failures`,
  `api/admin-emails/{id}/resume` (GET for the count, POST to resume),
  `api/admin-emails/usage` and `api/admin-emails/activity` (Administrator
  only).

Fixes:

- **Email preview spacing**: the email body on the confirmation step and an
  email's details page now shows blank lines and runs of spaces exactly as
  they'll be sent.
- **PostgreSQL**:
  - `install.ps1 -CreateDatabase` now creates the database when it doesn't
    exist; before, it skipped the create and failed on the first script.
  - A fresh install no longer fails on `03_threads.sql` / `04_posts.sql`,
    whose one-time backfills read tables that aren't created until later.
  - `install.ps1` runs on Windows PowerShell 5.1 as well as PowerShell 7.
  - The insert procedures that return a new id no longer give their other
    parameters defaults, which PostgreSQL rejects, so they install again;
    creating a post, which left out the id placeholder, works again too.
  - Re-running `install.ps1` on an existing database works:
    `fn_role_name` is replaced in place rather than dropped, which failed
    because `vw_post_details` depends on it.
  - Registering, logging in and the other username/email lookups work: the
    API now passes those values as `citext`, which the lookup functions
    expect.

Upgrading from v1.2.0: deploy the new build of the App and API (and
rebuild any mods), then re-run `install.ps1` for your database. It creates
the three new tables (`AdminEmailFailures`, `AdminEmailDeliveries`,
`EmailSendLog` / `admin_email_failures`, `admin_email_deliveries`,
`email_send_log`) and their procedures, and `Upgrades/v1.3.0.sql` adds
`AdminEmails.PausedUntil` and two columns to the display settings table
(`MaxEmailsPerHour`, `MaxEmailsPerDay`, both 0) / `admin_emails.paused_until`,
`max_emails_per_hour`, `max_emails_per_day`. Existing rows aren't touched.
On PostgreSQL this also installs the fixed procedures and functions above.
New API settings, all optional: `AdminEmail:MaxPerHour`,
`AdminEmail:MaxPerDay` (default 0 = no limit) and
`AdminEmail:SendLogRetentionDays` (default 30); see Configuration.

### v1.2.0

New features:

- **Email Users** (Admin > Email Users, and "Email this user" on a user's
  admin page). An admin writes a plain-text email (`{username}` is filled
  in per member) to all members, members with one role, or one member,
  and picks "from me" or "from the site's no-reply address". A
  confirmation step shows how many members it will reach, how many are
  left out because they opted out, and the exact From and Reply-To. Sending
  queues it: the API sends it in the background in throttled batches
  (`AdminEmail:BatchSize`, `AdminEmail:BatchDelaySeconds`) and records
  progress in a send log. An email cut off by an API restart is marked
  *Interrupted* and not resumed, so nobody gets it twice. Deleted
  (anonymized) accounts are never emailed. New API endpoints under
  `api/admin-emails` (Administrator only).
- **Opt-out.** Members get a "Receive emails from the forum team" tick box
  on their profile (on by default), and every admin email ends with a line
  saying how to turn it off. Ticking "Important service alert" sends to
  opted-out members too, with a line explaining why.

Upgrading from v1.1.1: deploy the new build of the App and API (and
rebuild any mods), then re-run `install.ps1` for your database. It
creates the two new tables (`AdminEmailOptOuts`, `AdminEmails` / `admin_email_opt_outs`,
`admin_emails`) and their procedures. Existing rows aren't touched. Set
`Smtp:FromEmail` to a no-reply address on your own domain, and see
`AdminEmail:AllowAdminFromAddress` under Configuration.

### v1.1.1

Fixes and changes:

- **Line breaks in posts and messages**: line breaks and blank lines typed
  into a text box were lost on display, so paragraphs ran together into one
  block. The BBCode renderer (`CoreBBCodeService.ParseBBCode`) now turns
  each line break into `<br />`, which covers posts, quotes, private
  messages, signatures, bios, announcements, reported message text, the
  editor preview and any mod that renders through `IBBCodeService`. Text in
  `[code]` blocks keeps its own line breaks as before, and a single line
  break right next to a `[quote]`, `[code]`, `[center]` or `[right]` tag is
  dropped, so tags written on their own lines don't add blank lines.
- **Line breaks in plain-text fields**: report reasons, moderator notes, the
  welcome message and the footer disclaimer, which aren't BBCode, now keep
  their line breaks too (new `.text-preserve-lines` CSS class).
- **Profile recent posts**: the one-line post preview on a member's profile
  now shows the post as plain text, without BBCode formatting.

Upgrading from v1.1.0: deploy the new build of the App and API (and
rebuild any mods). No database or settings changes.

### v1.1.0

New features:

- **Report an issue.** Signed-in members get a bug icon (tooltip "Report an
  issue") next to the user menu in the navbar. It opens a short form for a
  description, with a tick box to include the page they were on. The report
  goes into the existing admin report queue as a new **Site issue** report
  type (`ReportType.SiteIssue`, stored as type `4`) with no post, thread,
  message or member behind it, and is handled with the same status, notes
  and resolve workflow as any other report. The report list and details show
  it as "Site issue" with a link to the page (if included) instead of a
  content link. Only site-relative page addresses are stored.
- **Open reports alert.** Moderators and administrators see a flag icon in
  the navbar with a badge counting reports that are still Pending or
  Investigating, linking to the report queue. Like the unread PM badge, it's
  rendered with the page, polled every 30 seconds, and shows a toast when
  the count goes up. New API endpoint: `GET api/reports/open-count`
  (Moderator/Administrator only); `GET api/reports/stats` now also counts
  user and site issue reports.
- **Forum time zone.** New **Time Zone** setting under Admin > Settings,
  listing every time zone the server knows. The choice is stored as an IANA
  id (e.g. `Europe/London`), which works on Windows and Linux hosts. Every
  date on the site is converted from UTC to that zone for display (one
  shared helper, `DateFormatHtmlHelperExtensions`, backed by
  `MvcBB.Shared.Services.ForumTimeZone`), and announcement start/end dates
  and account lock times are entered in it and converted to UTC before
  they're saved. **Default: blank, meaning the web server's own local time
  zone**, which is how dates were shown before, so an upgraded forum looks
  the same until an admin picks a zone.
- **Portal home page slots.** Four new ModKit view slots on the home page:
  `home.left` (left column, under Quick Links), `home.center.top` (centre,
  above Latest Discussions), `home.center` (centre, below it) and
  `home.right` (right column, under Statistics/Newest Members), all with
  `PageSlotContext`. The existing `home.sidebar` slot is unchanged and still
  renders under Quick Links, just before `home.left`. Empty slots render no
  markup, so the page is unchanged without mods. See section 7.1 of
  `docs/ModKit-ViewSlots.md`. Existing mods load and run unchanged.

Fixes and changes:

- **Post report links**: on the report details page, a reported post now
  opens its thread at that post. Previously the post's id was used as a
  thread id, opening the wrong thread or none. A thread or post that no
  longer exists is shown as unavailable instead of a broken link.
- **Message report links**: message reports no longer link to the message
  page, which only the sender and recipient can open.
- **Reported message text**: moderators and administrators can read the
  text of a reported private message on the report details page (and only
  there), with a note that it's shown because the message was reported.
  Normal message privacy is unchanged: the message itself still only opens
  for its sender and recipient.
- **Who can report a message**: only the recipient of a private message can
  report it. The Report button shows only for them; anyone else gets "not
  found", so message ids can't be probed.
- **User reports on SQL Server and PostgreSQL**: reports about a member
  (type `3`) were rejected because the reports table's check constraint and
  content-exists function only knew types 0 to 2. Both now accept types 0
  to 4.

Settings and data:

- `DisplaySettings` gains `TimeZoneId` (blank = server local time).
- Reports gain `PageUrl` (site issue reports only).
- Timestamps were already written in UTC by every provider (`DateTime.UtcNow`
  in the API, `SYSUTCDATETIME()` on SQL Server, `timestamptz` on
  PostgreSQL), so **existing data needs no migration** and none is
  rewritten. The one exception is dates typed into admin forms before
  v1.1.0 (announcement start/end dates and account "locked until" times):
  those were saved exactly as typed and are now read as UTC, so on a server
  that isn't on UTC they'll show shifted by the zone's offset. Check any
  scheduled announcements and timed locks after upgrading and re-save them
  if needed.

Upgrading from v1.0.0:

1. Stop the App and API, deploy the new build of both (and any mods).
2. **SQL Server / PostgreSQL**: re-run `install.ps1` in `Database/SQL` or
   `Database/PostGresSql` against the existing database. It now runs the
   guarded `Upgrades/v1.1.0.sql` straight after the table scripts (adds the
   new columns and widens the report type check), then recreates the
   functions and procedures. It's safe to re-run and never drops data. The
   upgrade script can also be run on its own first (see its header).
   **InMemory**: nothing to do.
3. Start the API, then the App, and pick a time zone under Admin > Settings
   if the server's local zone isn't the one the forum should use.

### v1.0.0

First release. Everything described above, including:

- Forums: nested board categories, private and inactive boards, threads with
  lock/sticky/soft-delete, BBCode posts with images, quotes, edit history and
  likes, polls, thread subscriptions by PM and/or email, activity icons and
  stored thread statistics.
- Home page Latest Discussions ordered by most recent activity, with thread
  markers, last poster details and accurate forum-wide statistics.
- Members: registration (optional Turnstile, can be closed), password reset,
  profiles and avatars, post-count ranks, custom titles, member directory,
  Team page, and private messages with live unread alerts.
- Moderation: roles with account anonymization, content reports, search,
  write-time word filter, BBCode and smilie management.
- Administration: dashboard, site-wide announcements, display settings,
  password policy with forced resets, and full user management including
  account locks and admin-created accounts.
- Mod framework (`MvcBB.ModKit`) with drop-in install, version
  compatibility checks, self-installing schema and admin enable/disable.
- Three data providers (InMemory, SQL Server, PostgreSQL) behind one set of
  repository interfaces, with an API database status page.
- Light/dark theme and app version in the footer.
- Security hardening: signed-in-by-default API, role-based admin actions,
  read-only service token, separate user/service token keys, session
  revocation on lock/demote/password change, BBCode XSS protection, safe
  upload and delete paths, and browser security headers.
