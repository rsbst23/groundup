# Demo videos (GU-160)

Videos of 2 to 5 minutes (about 5 for the more complex topics) for developers who would build on GroundUp. Project
Tracker is the example; every video says what any application gets. Later instructional videos, and maybe a YouTube
channel.

## How they are made
- Scripted Playwright recordings in `apps/ProjectTracker/ProjectTracker.Web/demo/`, separate from the e2e tests. One
  command per video; re-recorded after a UI change.
- 1920x1080. Slowed pacing; a pause on what matters.
- Title cards, captions and highlights drawn into the recorded page; code slides (real GroundUp code, highlighted)
  and Swagger for the developer side.
- Narration with a free Edge neural voice; `ffmpeg-static` joins the pieces (one per browser, so per person and app)
  and the voice. Both are npm dev packages: nothing is installed on the machine.
- Each video creates the world it shows (new people and organization), so it runs on any dev environment.
- Videos go to `demo/videos/` (git-ignored).

## Every video's shape
1. **Title.**
2. **The idea**, in general terms (any application).
3. **Into the demo**, always said: "We'll use Project Tracker, a sample application we built on top of GroundUp."
   One sentence, not a tour of Project Tracker (a Project Tracker introduction video comes later). Then who is in the
   story and what each does.
4. **Project Tracker shows it**, from its home page: how each page is reached, not a jump to it. A story with people,
   and a spoken transition each time the screen moves to another person or app ("Now, Ada…", "Let's look at
   Keycloak"). Say why each step matters, not only what happens.
5. **Other tools** (Keycloak, Aspire, Mailpit): say what the tool is for in the story and that the series does not
   teach it.
6. **Under the hood**, always with the same segue card and line: "That's the demo. Now let's look under the hood:
   what a developer writes to get all of this, and what GroundUp does for them." Then one idea per slide, read
   slowly, each line highlighted as it is explained: the registration, the settings, what the service does, the call
   from your own code, the extension points.
7. **Where else it fits.**
8. End card: GroundUp, and the next video.

## Narration style
Plain, spoken English for developers: short sentences, no marketing words, real names of types and methods. About
140 words a minute.

## The series
0. Project Tracker, the sample application (later, once it is further along)
1. What GroundUp is (framework, modular packages, API or SDK)
2. Multitenancy
3. Standard and enterprise organizations, in two parts (the pilot, GU-161): 3a creating one (version 2:
   `03a-v2-creating-an-enterprise-organization.md`), 3b the company's own sign-in
4. Auth flows (sign-up, invitations and join links, enterprise sign-in, several organizations)
5. Roles, policies and permissions, and where they are enforced
6. Requests, responses and errors (OperationResult, error codes, field errors, correlation IDs)
7. Lists: filtering, sorting, paging, search
8. Access per scope
9. Cascading settings
10. Sign-in keys
11. Events and the outbox
12. Audit
13. Object-level security (script written: `13-object-level-security.md`)
14. Observability
