# Survey Share Links Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let survey managers create unguessable share links (signed-in or public+CAPTCHA) through which respondents answer a published survey inside GSS, saved to the legacy response tables.

**Architecture:** One new table `dbo.SurveyShareLink`; each link's `ApplicationId` GUID marks its launches and responses. Respondent routes reuse `SurveyLaunchService` (form, save) with new launch sources `SsoLink`/`PublicLink`. Tokens: 16 random bytes, SHA-256 hash for lookup, AES-256-GCM cipher for manager re-display.

**Tech Stack:** .NET 10, Dapper, DbUp, FluentValidation, xUnit/Moq/FluentAssertions, NetArchTest, Cloudflare Turnstile (typed HTTP client).

**Spec:** `.docs/features/survey-share-links-feature.md` (backend only; the gss-ui work in its Code Map is a separate plan in the gss-ui repo).

## Global Constraints

- Follow `CLAUDE.md`: layers point inward; `Result<T>` from services; `Response<T>` from controllers; no `try/catch` around cache calls; UTC via injected `TimeProvider`.
- Migration name `yyyyMMdd-HHmmss-GSS-024-Survey-Share-Links.sql`, idempotent, expand-only, append its SHA-256 to `KnownScripts` in `tests/GSS.ArchitectureTests/MigrationScriptTests.cs`. Everything in `dbo`.
- Token: 16 bytes from `RandomNumberGenerator`, 22 base64url chars no padding; `TokenHash` `binary(32)` = SHA-256 of raw bytes; `TokenCipher` `varbinary(64)` = 12-byte nonce + 16-byte ciphertext + 16-byte tag; AAD = link ID + key version. Token never logged, never stored in plain text.
- `AccessMode` is `Sso` or `Public`, fixed at creation. Launch lifetimes: signed-in 2 h, public 30 min (configurable).
- Check order on every token/launch call: link exists, not deleted, active → survey published (`Survey.IsActive`) → access mode matches route.
- Rate-limit policies `share-link-open` (30/min) and `share-link-save` (10/min), per IP, listed in `ApiPipeline:RateLimiting:Policies`.
- Secrets (`ShareLinks__TokenKeys__1`, `Captcha__SecretKey`) via env only; tracked settings hold placeholders; add to `.env.example`.
- Every create route carries `[Idempotent]` (manage POST only). Launch creation is NOT idempotent and never in a Unit of Work with an external call.
- Required checks before done: the five commands in `CLAUDE.md` plus integration tests if SQL Server is available.

## Review Focus

- Token route value that is not 22 base64url chars → 404 with no DB query.
- Two concurrent first saves by one signed-in person → one response; second updates it.
- Public launch saved twice → second is 409; one CAPTCHA never yields two responses.
- Survey unpublished after launch creation → signed-in save and form both refuse.
- Questions of MIS drop-down types (Region/Center/Zone/KathaSevak; Pujya Saint on public) → 409 at create and again at launch.
- Anonymous survey (`PersonId` null, `CreatedBy` set) still finds "my response".
- CAPTCHA provider down → 503, never a silent pass.

---

## File Structure

- Core: `Entities/SurveyShareLink.cs`, `Interfaces/ISurveyShareLinkRepository.cs`, `Interfaces/Services/ICaptchaVerifier.cs`; edit `Models/SurveyLaunchRecord.cs`.
- Util: `Models/ShareLinkOptions.cs`, `Models/CaptchaOptions.cs`.
- Business: `Helpers/ShareLinkTokens.cs`, `Services/ShareLinkTokenProtector.cs`, `Services/SurveyShareLinkService.cs` (manage), `Services/ShareLinkLaunchService.cs` (respondent), DTOs, validators.
- Infrastructure: migration, `Repositories/SurveyShareLinkRepository.cs`, additions to `SurveyResponseRepository`, `Services/External/TurnstileCaptchaVerifier.cs`.
- Api: `Controllers/SurveyShareLinkController.cs`, `PublicShareLinkController.cs`, `SignedInShareLinkController.cs`, settings, rate limits.

---

### Task 1: Token primitives and protector

**Files:**
- Create: `src/GSS.Business/Helpers/ShareLinkTokens.cs`, `src/GSS.Business/Services/ShareLinkTokenProtector.cs`, `src/GSS.Util/Models/ShareLinkOptions.cs`
- Test: `tests/GSS.UnitTests/Business/Helpers/ShareLinkTokensTests.cs`, `tests/GSS.UnitTests/Business/Services/ShareLinkTokenProtectorTests.cs`, `tests/GSS.UnitTests/Util/ShareLinkOptionsTests.cs`

**Interfaces:**
- Produces: `static class ShareLinkTokens { string Generate(); bool TryParse(string token, out byte[] raw); byte[] Hash(byte[] raw); string Encode(byte[] raw); }`
- Produces: `interface IShareLinkTokenProtector { (byte[] Cipher, byte KeyVersion) Protect(int linkId, byte[] raw); string? Reveal(int linkId, byte[] cipher, byte keyVersion); bool NeedsRotation(byte keyVersion); }`
- Produces: `ShareLinkOptions { Dictionary<byte,string> TokenKeys; byte TokenKeyVersion; TimeSpan SignedInLaunchLifetime = 2h; TimeSpan PublicLaunchLifetime = 30m; }` implementing `IValidatableObject`.

- [ ] **Step 1: Write failing tests** — `Generate_Is22Base64UrlChars`; `Generate_TwiceDiffers`; `TryParse_RejectsWrongLengthOrAlphabet` (21/23 chars, `+`, `/`, `=`, empty); `Hash_IsSha256OfRawBytes`; protector `Protect_Reveal_RoundTrips`; `Reveal_WithOtherLinkId_ReturnsNull`; `Reveal_WithOtherKeyVersion_ReturnsNull`; `Reveal_WithRemovedKey_ReturnsNull`; options `Validate_Fails_ForMissingCurrentKey`, `..._ForKeyNot32Bytes`, `..._ForNonBase64Key`.
- [ ] **Step 2:** `dotnet test tests/GSS.UnitTests --no-restore --filter "FullyQualifiedName~ShareLink"` → FAIL (types missing).
- [ ] **Step 3:** Implement per Interfaces; `AesGcm` with 16-byte tag, AAD = `BitConverter.GetBytes(linkId)` + key version byte; mirror key validation of `src/GSS.Util/Models/LegacySurveyEntryOptions.cs`; register options with `ValidateOnStart`.
- [ ] **Step 4:** Rerun → PASS.
- [ ] **Step 5:** `git add` + `git commit -m "feat: share link token primitives"`.

### Task 2: Migration, entity, repository

**Files:**
- Create: migration script, `src/GSS.Core/Entities/SurveyShareLink.cs`, `src/GSS.Core/Interfaces/ISurveyShareLinkRepository.cs`, `src/GSS.Infrastructure/Repositories/SurveyShareLinkRepository.cs`
- Modify: `src/GSS.Core/Models/SurveyLaunchRecord.cs` (add `SurveyLaunchSources.PublicLink = "PublicLink"`, `SsoLink = "SsoLink"`), `src/GSS.Infrastructure/Repositories/SurveyResponseRepository.cs` + its Core interface, `tests/GSS.ArchitectureTests/MigrationScriptTests.cs`, DI in `Infrastructure/DependencyInjection.cs`
- Test: `tests/GSS.IntegrationTests/Repositories/SurveyShareLinkRepositoryTests.cs`

**Interfaces:**
- Produces: `ISurveyShareLinkRepository : IRepository<SurveyShareLink>` plus `Task<SurveyShareLink?> GetByTokenHashAsync(byte[] hash, ct)`, `Task<SurveyShareLink?> GetByApplicationIdAsync(Guid, ct)`, `Task<IReadOnlyList<SurveyShareLink>> GetBySurveyAsync(int surveyId, ct)`, `Task<IReadOnlyList<Guid>> GetSsoApplicationIdsAsync(int surveyId, ct)`, `Task<IReadOnlyList<SurveyShareLink>> GetNeedingRotationAsync(byte currentVersion, int take, ct)`.
- Produces on response repo: `Task<SurveyResponse?> FindLinkResponseAsync(int surveyId, IReadOnlyList<Guid> applicationIds, int personId, ct)` (lowest `SurveyResponseId`), `Task<Dictionary<Guid,int>> CountByApplicationIdsAsync(int surveyId, IReadOnlyList<Guid> ids, ct)`.

- [ ] **Step 1: Write failing integration tests** — round trip; unique `TokenHash` and `ApplicationId`; `FindLinkResponseAsync_FindsAnonymousSurveyResponse` (PersonId null, CreatedBy set); `..._IgnoresPublicAndHostApplicationRows`; `..._FindsViaSecondLinkOfSameSurvey`; counts count one row once. `SchemaDesignIntegrationTests` must pass for the new table.
- [ ] **Step 2:** Run integration filter → FAIL.
- [ ] **Step 3:** Write migration (table per spec Data Model: CHECK on `AccessMode`, FK + index on `SurveyId`, unique indexes, `datetime2(3)`; widen `CK_SurveyLaunch_Source` guarded by name check; add `IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy` filtered `[IsDeleted] = 0`). Repositories follow the `Select` + helpers pattern in CLAUDE.md. Append SHA-256 to `KnownScripts`.
- [ ] **Step 4:** Run integration + `MigrationScriptTests` → PASS.
- [ ] **Step 5:** Commit `feat: share link table and repository`.

### Task 3: Manage service and controller

**Files:**
- Create: `src/GSS.Business/Services/SurveyShareLinkService.cs` (+ interface), DTOs `SurveyShareLinkDto`, `CreateSurveyShareLinkDto`, `UpdateSurveyShareLinkDto` with validators, `src/GSS.Api/Controllers/SurveyShareLinkController.cs` (extend `SurveyScopedControllerBase`)
- Test: `tests/GSS.UnitTests/Business/Services/SurveyShareLinkServiceTests.cs`, `tests/GSS.UnitTests/API/Controllers/SurveyShareLinkControllerTests.cs`

**Interfaces:**
- Consumes: Task 1 tokens/protector, Task 2 repos, `ISurveyService.GetDetailAsync`, `SurveyQuestion` access for question types.
- Produces: `ISurveyShareLinkService { Task<Result<SurveyShareLinkDto>> CreateAsync(int surveyId, CreateSurveyShareLinkDto, ct); Task<Result<IReadOnlyList<SurveyShareLinkDto>>> ListAsync(int surveyId, ct); Task<Result<SurveyShareLinkDto>> UpdateAsync(int surveyId, int linkId, UpdateSurveyShareLinkDto, ct); Task<Result> DeleteAsync(int surveyId, int linkId, ct); }` and `ShareLinkQuestionRules.Check(IEnumerable<SurveyQuestionDto>, string accessMode) -> string[] blocking question names` (Region/Center/Zone/KathaSevak Drop Down always; Pujya Saint Name on `Public`).
- DTO `Url` = `{ShareLinks:UiBaseUrl}/f/{token}`; add `UiBaseUrl` to `ShareLinkOptions` (`[ExternalHttpsUrl]`).

- [ ] **Step 1: Failing tests** — unpublished survey → `Conflict`; `ClosesAt <= OpensAt` → `Failure`; `MaxResponses < 1` validator error; blocked question types → `Conflict` naming questions per mode; create stores hash+cipher, never plain token; list returns decrypted URL and response count; update cannot change mode; delete is soft; controller: routes `surveys/{id:int:min(1)}/share-links[/{linkId:int:min(1)}]`, `[AsmAuthorize]` SUR View/Create/Update/Delete, POST has `[Idempotent]`, 201 on create, 204 on delete.
- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3:** Implement. Generate token, `Protect` after the row has an ID (insert then update cipher inside `unitOfWork.ExecuteInTransactionAsync`); log with `LoggerMessage`, no token. Add `RouteConstraintTests` coverage if needed.
- [ ] **Step 4:** Run → PASS.
- [ ] **Step 5:** Commit `feat: manage survey share links`.

### Task 4: Signed-in respondent flow

**Files:**
- Create: `src/GSS.Business/Services/ShareLinkLaunchService.cs` (+ `IShareLinkLaunchService`), `src/GSS.Api/Controllers/SignedInShareLinkController.cs`, DTOs `ShareLinkInfoDto`, `ShareLinkLaunchDto` (`LaunchKey`, `ExpiresAt`, `HasResponse`)
- Modify: `SurveyLaunchService` save path (see below), `src/GSS.Api/Controllers/…` rate-limit config in `appsettings.json`
- Test: `tests/GSS.UnitTests/Business/Services/ShareLinkLaunchServiceTests.cs`, `tests/GSS.UnitTests/API/Controllers/SignedInShareLinkControllerTests.cs`, integration `ShareLinkSignedInFlowTests.cs`

**Interfaces:**
- Produces: `GetInfoAsync(string token, ct) -> Result<ShareLinkInfoDto>` (name, `accessMode`, `state` Open/NotYetOpen/Closed/Full, `captchaSiteKey` for public); `OpenSignedInAsync(string token, int personId, ct) -> Result<ShareLinkLaunchDto>`; access object `new SurveyLaunchAccess(SurveyLaunchSources.SsoLink, personId)`.
- Save: in `SurveyLaunchService.SaveResponseAsync`, for `SsoLink` launches take `sp_getapplock` `share-link-response:{surveyId}:{personId}` (transaction-owned), find via `FindLinkResponseAsync` (all of the survey's SSO link GUIDs), update that row keeping its `ApplicationId`, else insert with the launch's `ApplicationId`; require `Survey.IsActive`; skip log EventId 3215 for link sources. Response columns per spec table (`CreatedBy`=person; `PersonId` per anonymity table).

- [ ] **Step 1: Failing tests** — unknown/revoked/deleted/unpublished link → NotFound; Public link on signed-in route → NotFound; `state` computation from dates, cap (existing respondents never count against cap); `OpenSignedInAsync` writes launch with `SsoLink`, `UserId=PersonId=pid`, link `ApplicationId`, 2 h expiry; no response + closed/full → `Conflict`; existing response + closed → still opens; save on unpublished survey refused; first save inserts, second (via second link) updates and keeps original `ApplicationId`; anonymity table rows; integration: two concurrent first saves → one row; edit via another link counted once; controller needs auth (no `[AllowAnonymous]`), no `[AsmAuthorize]`, routes `share-links/{token:regex(^[A-Za-z0-9_-]{{22}}$)}` and `share-links/launches/{launchKey:guid}/...`, bad token shape → 404 without service call.
- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3:** Implement. `GET share-links/{token}` lives on a small anonymous controller shared with Task 5 (rate-limit `share-link-open`). Reuse `SurveyLaunchService.CreateAsync`/`GetFormAsync`/`GetAssetAsync`; re-run `ShareLinkQuestionRules` when opening.
- [ ] **Step 4:** Run unit + integration → PASS.
- [ ] **Step 5:** Commit `feat: signed-in share link respondent flow`.

### Task 5: CAPTCHA verifier and public flow

**Files:**
- Create: `src/GSS.Core/Interfaces/Services/ICaptchaVerifier.cs` (`Task<CaptchaResult> VerifyAsync(string token, string? clientIp, ct)`; `CaptchaResult` = `Passed | Failed | Unavailable`), `src/GSS.Infrastructure/Services/External/TurnstileCaptchaVerifier.cs` (extends `HttpServiceBase`), `src/GSS.Util/Models/CaptchaOptions.cs` (`VerifyUrl` `[ExternalHttpsUrl]`, `SiteKey`, `SecretKey` `[Required]`), `src/GSS.Api/Controllers/PublicShareLinkController.cs`
- Modify: `HttpClientRegistrationExtensions.cs` (register client; not in `CorrelatedClientNames`), `JsonContext`, `SurveyLaunchService` (public save: insert, mark launch used; per-link lock `share-link-cap:{linkId}` only when `MaxResponses` set), `.env.example`, `appsettings.json` placeholders, rate-limit policies
- Test: `tests/GSS.UnitTests/Infrastructure/TurnstileCaptchaVerifierTests.cs`, `ShareLinkLaunchServiceTests` additions, `PublicShareLinkControllerTests.cs`, integration cap test

**Interfaces:**
- Produces: `OpenPublicAsync(string token, string captchaToken, string? clientIp, ct) -> Result<ShareLinkLaunchDto>` (`Failure` for failed CAPTCHA → 400; outage → throw `ExternalServiceException(Unavailable)` → 503); access `new SurveyLaunchAccess(SurveyLaunchSources.PublicLink)`; saved public responses: `CreatedBy=0`, `PersonId` null.
- Launch "used" marking: reuse existing launch row (delete or mark consumed in the same transaction as the insert; second save → `Conflict`).

- [ ] **Step 1: Failing tests** — verifier maps `success:true`→Passed, `false`→Failed, HTTP failure→Unavailable; CAPTCHA fail → 400; outage → 503; signed-in link on public route → NotFound; state not Open → `Conflict`; public launch 30 min; second save on one launch → 409; cap respected under 20 concurrent saves with `MaxResponses=5` (integration); sign-in-mode launches cannot be read by public routes and vice versa; no external call occurs inside a Unit of Work.
- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3:** Implement; CAPTCHA verified before any DB transaction opens.
- [ ] **Step 4:** Run → PASS.
- [ ] **Step 5:** Commit `feat: public share links with captcha`.

### Task 6: Cleanup, rotation pass, config and docs

**Files:**
- Create: `src/GSS.Api/HostedServices/ShareLinkTokenRotationHostedService.cs`
- Modify: `appsettings.json`, `.env.example`, `.docs/guides/local-secrets.md`, `.docs/README.md`, feature doc status (proposed → built, verify every claim), `CLAUDE.md` architecture list (new entity, `ShareLinks`/`Captcha` settings)
- Test: `tests/GSS.UnitTests/API/HostedServices/ShareLinkTokenRotationHostedServiceTests.cs`, architecture `ConfigurationFileTests` (new policies), `ScaffoldCompositionTests`/`verify-scaffold.ps1` unaffected

- [ ] **Step 1: Failing tests** — rotation pass re-encrypts rows on old version, token unchanged after; rows with a removed key are skipped; expired public/sso launches deleted by existing cleanup (confirm no change needed).
- [ ] **Step 2–4:** Implement, run full required checks from `CLAUDE.md` (`dotnet format`, build, unit, architecture, `pwsh scripts/verify-scaffold.ps1`, integration if SQL available) → all PASS.
- [ ] **Step 5:** Commit `feat: share link rotation, config and docs`.

---

## Self-Review

- Spec coverage: data model/token storage (T1–2), endpoints (T3–5), business rules and anonymity (T4–5), MIS drop-down refusal (T3–4), authorization (T3–5), rate limits (T4–5), key rotation (T6), docs (T6). Not covered here by design: gss-ui (page, Share step, QR, `_headers`, SSO callback change) and token log redaction before go-live (listed in Known Limits; add as a follow-up task once ApiPipeline.NET behavior is confirmed).
- Decisions confirmed: GSS-024, Turnstile, spec MIS drop-down refusal (assignment-type restriction still open).
