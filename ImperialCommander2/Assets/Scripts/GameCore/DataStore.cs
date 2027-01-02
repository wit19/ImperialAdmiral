using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Saga;
using UnityEngine;

public static class DataStore
{
	// FORK VERSION LAW (T. 03.11, counter rhythm updated 04.11):
	// TitleController.CheckVersion compares the LATEST RELEASE TAG of our fork
	// (wit19) against THIS string. NEW PROJECT (06.11.): the fork flies under
	// its own name "Imperial Admiral" now (Tilman/GlowPuff asked for distance
	// from "Imperial Commander", upstream stays untouched as the origin) -
	// versioning restarts at v1.0.0, plain semver, no build counter.
	// TAG LAW (T. 07.11, replaces the tag-per-push law): strict
	// v<maj>.<min>.<pat> tags are cut ONLY at a release act, by T., on
	// the chosen commit; dev pushes tag v<next>-dev.N instead - the update
	// parser accepts exactly-three-integers only, so dev tags never move
	// the check. THIS string carries that same -dev.N between releases,
	// which makes a dev build honestly orange on the title icon (it IS not
	// the release); a release build resets it to the plain tag and turns
	// green again. A GitHub RELEASE is only ever created when T. says
	// so (04.11, after an auto-created #1007 release was deleted).
	public static readonly string appVersion = "v1.0.12-dev.15";	// dev tree between releases; the 07.11 versioning law bakes the next-planned version with a -dev.N push counter here (release act resets it to the plain vX.Y.Z tag T. cuts; the update check only honours strict v<maj>.<min>.<pat> tags, so a -dev build honestly shows orange). P35 lockstep law (07.11): every dev tag commit bumps THIS constant and TacticalAiBuildStamp.Value in the same commit - the title badge must tell the same truth as the build stamp. RELEASE ACT 15.11: the plain v1.0.2 tag; the next dev hop on main resets this line to v1.0.3-dev.1 (executed by P43 21.11.; P44 dev.2, P45 dev.3, P46 dev.4 21.11., P47 dev.5, P48 dev.6, P49 dev.7 all 24.11.; P50 dev.1 25.11., P51 dev.2 25.11.; the persona hops dev.3-dev.5 (25.11.) were tagged WITHOUT a stamp bump (P35 deviation, recorded honestly here). RELEASE ACT 24.11: the plain v1.0.3 tag (popup doctrine-first, Primärziel term, soft-wish brackets, duty wording, blocker board choice). The next dev hop on main resets this line to v1.0.4-dev.1 (executed; P52 dev.6 26.11. tagged with stamp after the persona-hop deviation; P53 dev.7 27.11. EN copy surgery + language parity gates; dev.8 27.11. P53 follow-up EN read-through fixes; dev.9 27.11. De-Gegenlesung mit Token-Zensus; P54 dev.10 28.11. Sterbefenster-Gesetz: Reihenfolge-Vorhebung + Anlassgrenze der Buff-Kette; P55 dev.11 28.11. Regelfakt-Korrektur: Abnutzungs-Rabat aus der Stärke-Effizienz-Matrix entfernt - Wunden senken die Feuerkraft nie; Release-Makeup: RiskPosture-Label 'Vitalität voll: voller Angriff' -> 'Keine Verwundung: kein Grund zur Vorsicht - Angriff' (das Label beschrieb nie den Branch - hurt-Schwelle, nicht Voll-Vitalität - und nährte den falschen Glauben 'verwundet -> weniger Angriff'). RELEASE ACT 28.11: the plain v1.0.4 tag (P54 Sterbefenster-Gesetz, P55 Regelfakt Wunden/Feuerkraft, RiskPosture-Label-Makeup). The next dev hop on main resets this line to v1.0.5-dev.1 (executed; P56 dev.1 29.11. Onslaught-Landung: Wunden-Reset beim Rückkauf nachgestellt - der letzte Landungspfad ohne die Zeile; T. Playtest 29.11.; P57 dev.2 29.11. Anfahrtsgesetz der Beschaffung: Runden-Restbudget x gedruckter Speed gegen Anker-Distanz, nicht erreichbare Käufe rutschen hinter erreichbare - T. "GO 57"; P58 dev.3 01.12. Player-44-Hop: Zahlenrad-Gesetz - der Rückkauf-Reset ist schaden-only, DM-gedrehte Figuren-Nummern überleben jede Landung (Shared Rail, declared wie P56); CORE12 echtes Nameplate: die stale Upstream-Plakette "RU-CORE12.json" (Import a7bb921) tötete still die ganze Missions-Datenbahn (DP-Anker, M14e-Hero-Entries, Duty-Truth) - neuer MissionFileNameGate nagelt Platte==Dateiname über alle 138 Missionen fail-closed; P59 dev.4 01.12. Verwundeten-Sprung (Player-44.log DG016, T. "verwundete Truppen sollen nach oben springen"): verwundete Gruppe mit Top-Half-Printed-EV reitet Klasse 4 über alle Reaktionsklassen (auch über die Wachzone); Supporter springen nie (T.: Offiziere mit Abstand die schwächste Gruppe), volle Vitalität und schwache Felder springen nicht, S2+ wie R1 - P54 Sterbefenster bleibt als Klassen-Lift der Supporter-Spur; P60 dev.5 + P61 dev.6 01.12. were tagged while THIS line sat at dev.4 (P35 half-deviation, recorded honestly here - the stamp was ahead, the badge lagged); P62 dev.7 01.12. Skill-Modifier-Gesetz (T. "Go", Player-44 r6: Diala Passil "Kunst der Bewegung"): tactical_pattern_weights.json bekommt das dritte Mod-Regal skillModifiers, keyed by SKILL-ID (Namen sind in 12 Sprachen lokalisiert, Ids nicht - diala05 trägt jede skills.json); die gedruckte Karte lässt Figuren frei durchqueren, also zahlt die Doktrin-Würfel nicht mehr Blocker-Züge für eine Mauer, die die Trägerin ignoriert (blocker -20, additiv/geclamped wie Posture-Mods, weich: eine Zeile dünnen, nie eine Rolle löschen); Träger-Lesung nur über die EIGENE Campaign-Skill-Liste der eingesetzten, nicht besiegten Helden (ProfileFor merged live hero.campaignSkills - Public-Truth wie im ORD-Fokus-Layer); Null-Law: ohne Key/ Träger/Campaign bit-identisch zu jedem pre-P62 Goldenen Vektor; Lockstep hiermit wiederhergestellt (beide Zeilen auf dev.7); P63 dev.8 01.12. Wartepflicht des Haltens - Reichweite-Gesetz (T. "GIO", Player-44.log r1: Sturmtruppen leaden mit Halten, obwohl weit kein Rebell stand - "ein verschenkter Zug"): Halten-Feld ohne nachweisbaren Helden in Reichweite reitet Klasse -1 hinter die Basis, als Allerspäteste ("in der Hoffnung, dass bis dahin ein Held in Reichweite gelaufen ist"); Lesung pro Tastendruck frisch - betritt ein Held nachweisbar das Halt-Gelände, führt dieselbe Spur wieder vorn ("ist ein Held in Reichweite, dann wie gehabt"); Reichweite = Raum-Skala des Sektions-Glaubens (alle Figuren scharf in DER Sektion des Helden-Faktankers - ein Live-Board kennt nie Koordinaten); zwei Spuren (Wachzone-Push ohne Scharfheit wartet; guard-Basis ohne Helden-Anker auf eigenem scharfem Grund wartet, nie promotion); P59-Klasse-4 und alle R-Pushes überschreiben bleiben; opt-in wzReachGate - ohne Gate bit-identisch, alle Altdaten grün; P64 dev.9 02.12. Splash-Gesetz der Blockierer-Wahl (T. 02.12.: Fenns Karten fenn07 "Elitesoldat der Rebellion" heben die Explosion 1 auf 2, fenn05 "Unterstützungsfeuer" addiert Schaden/Betäubung - gedrängt stehende Blockierer-Trupps sind gegen diesen Fenn Selbstmord: zwei Angriffe x Flächenschaden löschen bis zu 6 Lebenspunkte in einer Runde): die skillModifiers-Zeilen des Regals (P62-Idiom, reiner Datensatz, KEIN Code) drosseln den Blockierer-Wurf bei lebender Trägerin -40 (fenn07) bzw. -30 (fenn05), kombiniert -70 nimmt auch die Tier-Basis-Zeile (Wampa/Rancor 48) komplett aus dem Wurf, einzeln bleibt ein Stummel; Null-Law: ohne Karte im live-Regal der eingesetzten Helden bit-identisch; Nebenfund: Ru/skills.json trug seit Import a7bb921 ein illegales Trailing-Comma - legalisiert; P64b dev.10 02.12. Massiv-Ausnahme des Splash-Gesetzes (T. 02.12.: "Gewaltige Figuren können dennoch blockieren, da der Flächenschaden von Fenn bei denen keine Auswirkung hat" - gedrucktes Massive ignoriert Flächenschaden): Reserviert-Schlüssel $massiveExempt in den skillModifiers-Zeilen (Lader hebt ihn ins SkillModsNoMassive-Set, NIE in die Int-Zeilen), Bridge aggreiert doppelt - Massive Gruppen ziehen unter dem flagfreien Aggregat, AT-ST/Rancor & Co. blockieren die Bahn weiter, während dieselbe Fenn-Runde die normale Truppe vom Blockierer nimmt; diala05 bleibt flagged-frei (ein Massiv-Körper ist auch keine Mauer gegen eine Walkerin); ohne Flag im Regal beide Aggregate inhaltsgleich - alle Altdaten bit-identisch; P65 dev.11 02.12. Loadout-Kombo-Gesetz - Unterlauf HH-4 (T. 02.12.: "Falls wenn bei einer Waffe Unterlauf ausgerüstet hat, dann steigt sein Explosionsschaden auch - bei Fenn auch die Ausrüstung Unterlauf zu beachten, da sich so sein AoE akkumuliert"): drittes Mod-Regal loadoutCombos, keyed auf HELD-ID x getragene Ids (Item- UND Skill-Kanal, alle müssen auf DEMSELBEN eingesetzten unbesiegten Helden liegen) - item124 ist generische Ausrüstung (11 Sprachstores, Granatwerfer-Charakter: Lance-grenades/Wyrzutnia/Подствольный) und bleibt auf Helden ohne Explosions-Quelle inert; die Combo H2+item124 erreicht die gedruckte Explosion-2-Killerschwelle von fenn07 - gleicher Preis blocker -40, gleiches $massiveExempt; Akkumulation additiv (Karte + Ausrüstung = -80, auch die Tier-Basis ertrinkt); Träger-Lesung über prof.LoadoutItems (ApplyLoadout füllt live hero.campaignItems - Public-Truth wie die Skills); Prädikat CombosFiredFor im Core, Bridge verdrahtet nur; Null-Law: ohne Regal-Zeile/Combo bit-identisch). RELEASE AKT 02.12: the plain v1.0.5 tag (Player-44-Tranche: P56 Onslaught-Landung Wunden-Reset, P57 Anfahrtsgesetz der Beschaffung, P58 Zahlenrad-Gesetz + CORE12-Nameplate-Fix mit MissionFileNameGate über alle 138 Missionen, P59 Verwundeten-Sprung, P60 pointloser-Supporter-Bann, P61 Siegel-Anker Gesetz (Ausgang/Ausgangsfeld-Landung), P62 Diala-Blocker-Mod, P63 Wartepflicht des Haltens (Reichweite-Gesetz), P64/P64b Splash-Gesetz der Blockierer-Wahl + Massiv-Ausnahme, P65 Loadout-Kombo-Gesetz Unterlauf; dazu die Umsteiger-How-to-play-Blöcke für die Doktrinen in README und WIKI). RELEASE AKT 03.12: the plain v1.0.6 tag (EN-Textrevision nach Spieler-Feedback, zwei Runden über externen Review: Kartentexte imperativ und du-Form, decision c fuehrendes '? ' raus, Vollstreckungsbaum-Einrueckung, Notfall-Zweig in den Keep-Baeumen, Blocker Heldenfigur-Praezisierung, Wachzone-Bewegungsliste, Wachzone-Definition vereinheitlicht, Duty-Frage mit Marker-Erreichbarkeit, Wiki-und-Fixtures-Synchronlauf). The next dev hop on main resets this line to v1.0.7-dev.1; the hops P66-P68.1 (03.12.-04.12.: Positionsschiene + VIP-Gesetz + Sterbe-Sprung + Angriffs-Kaskade, dann Todesurteil-Skala und ihre Scharfstellung) were committed WITHOUT a dev tag and WITHOUT a stamp bump (P35 deviation, recorded honestly here) - and P69's own tag v1.0.7-dev.1 sits on a tree where THIS line and the build stamp still carried v1.0.6, which is exactly the wiki-vs-releases confusion T. flagged 08.12.; this docs-rebuild hop resets BOTH lines to v1.0.7-dev.2 and restores lockstep (the wiki digest now prints this stamp, generated - it can no longer name a release that was never cut); the wiki EN-surgery hop (T. 08.12.: "Das Wiki muss englisch sein") resets both to v1.0.7-dev.3; the docs de-publish hop (docs/ trimmed to WIKI+MECHANICS+ANDROID_build+images, gitignore allowlist) to v1.0.7-dev.4; its follow-through (ImperialCommander2/PLAYTEST_tactical-ai.md de-published too - historical dev-21 playtest package, kept as untracked local paper) to v1.0.7-dev.5. The clone-portability hop (census golden rows embedded in NeutralPreyGate.cs - the gate is green on a bare clone, no untracked doc dependency) to v1.0.7-dev.6; the repo-relative-paths hop (RepoRoot.cs discovers the root via the SagaMissions marker + IC2_REPO override - all 25 hardcoded gate paths gone) to v1.0.7-dev.7. RELEASE ACT 12.12: the plain v1.0.7 tag (P76 last-round dump window - the purse arms one window earlier, at the last popup whose purchase still lands in a played round; Lothal1 playtest 12.12, plus the fixture-meta gitignore pairing) - BOTH lines reset to the plain v1.0.7 per the P35 lockstep law; the next dev hop on main resets this line to v1.0.8-dev.1 (executed, P77 19.12.: the interior DP ban NEVER fired live - DPointPrefab.Init rewrites mapEntity.entityPosition into board units while the interior builder compared the authored tile units, every DP read tileless->Ambiguous->fail-open; InteriorUnity now reads the authored mission JSON like census/probe/gate (InteriorLaw.TryAuthoredPoint, 9 pinned harness vectors, [interior] dp_coords forensic), the tactical mission start sweeps the serialized per-card dgOverrides so stale bonus labels (playtest Hondo "+5 Ges.") die at the mission gate - legacy bit-identical, plus the TileManager.IsMapSectionActive null guard from the same log); P78 dev.2 19.12. Kettenpflicht des Komms-Inhabers (T. 19.12, playtest LOTHAL5 r2/r3: DG056 ritt Basis-letzter, waehrend sein gedruckter Komm DG058+Hondo noch haette verketten koennen): eine Gruppe mit gedrucktem Ketten-Komm steigt an die SPITZE IHRER EIGENEN Klasse, solange mind. ein legales Kettenziel im selben Pick noch pending ist (key hinter der Sterbefenster-Zeile - das Sterbefenster bleibt Vor-Gesetz (T. 19.12); keine Klassengrenze je ueberschritten - die Klassenleiter ist stehendes Gesetz (T. 19.12); S2+ wie P59, Null-Law: ohne Comms-Fact bit-identisch; Why-Zeile nennt Grund und Zahl; 6 Harness-Cases, davon 4 als komplette Aktivierungs-Durchlaeufe). RELEASE AKT 19.12.: beide Zeilen auf schlicht v1.0.8 (Tag v1.0.8; kumulativ v1.0.7..v1.0.8: P77 + P78 + Upstream-Merge). The next dev hop on main resets this line to v1.0.9-dev.1 (executed, P79 20.12.: FAQ-v4 interior enumeration - the Massive interior ban goes live on ALL seven printed expansion sets (stage-0 coupling QA docs/COUPLING_tile_ids_v1.md: app tile ids == printed FFG numbers, mission-layout match over 30 missions + the official FAQ v4 text), side-exact 137 interior tile sides + closure sentence for exterior, Core 37B asymmetry fixed (19B-37B interior, 37A forest exterior), census/gate/harness re-pinned in lockstep: 276 crosswalk rows all enumerated, 95 of 138 missions, 256 of 523 authored-active DPs drop for Massive cards without a D6 override, CORE4 Hangar now Banned and Clearing Open by law, gate repin lane dumppools added; classic mode and D6 untouched; Lothal (live campaign set) flips live for the first time) - BUT the reset reached only THIS comment, the CONSTANT stayed "v1.0.8" (P35 deviation, recorded honestly here: the badge lagged the stamp under tags v1.0.9-dev.1/dev.2 - the same failure class T. flagged 08.12., caught by T. 20.12.); P80 dev.2 20.12. the mission's own random draw asks the ONE usefulness gate (T. "setzte P80 um": RandomDeployment drew open groups by pure RNG within the cost budget - a Massive drawn on an interior map with no lawful landing stranded its deployment; the drawn card now passes the SAME single P41e gate MassiveBuyUseful, rejected draws leave the pool and the loop redraws, a dry pool deploys what was drawn before - purchase rails already asked the gate since P41e, starting groups stay authored content (never rewritten)); this fix commit carries the badge line to v1.0.9-dev.2 and the v1.0.9-dev.2 tag moves onto it (v1.0.9-dev.1 stays as tagged, deviation above is the record); the nightly-CI hops dev.5-dev.8 (21.12.) were tagged with the stamp moving while THIS line sat at dev.2 (P35 half-deviation, recorded honestly here - CI-only fixes, badge lagged again); the nightly Addressables-content hop (T. 21.12. Windows nightly test: LoadTile()::Empire_7B not found - StreamingAssets is gitignored so the CI player shipped with NO runtime catalog; NightlyBuild.Build() now runs AddressableAssetSettings.BuildPlayerContent BEFORE BuildPipeline) resets BOTH lines to v1.0.9-dev.9 and restores lockstep; the CI-green hop (compile fix AddressableAssetSettings lives in UnityEditor.AddressableAssets.Settings + 2020.3 PlayerSettings 2-arg applicationId API, both Roslyn-proven against the shipped DLLs; Android: stable nightly keystore secret + .nightly package id so nightlies self-update and co-exist with the official app) moves BOTH lines to v1.0.9-dev.10; the guard-layout hop (run 50764448792: content build GREEN but the flat aa/catalog.json guard fired exit 3 on all four platforms - 1.20 writes catalog.json INSIDE aa/<BuildTarget>, BuildScriptPackedMode.cs:513; guard now searches the tree and demands catalog AND bundles, Roslyn-proven again) moves BOTH lines to v1.0.9-dev.11; the nightly-page tree-law hop (T. 21.12.: the release page must document that desktop nightlies share the official save folder BY DESIGN while Android nightlies are a separate app whose campaign can NEVER migrate to the release tree - pick your tree before starting a campaign) moves BOTH lines to v1.0.9-dev.12; the guard-path hop (run 50768489371: SECOND green content build exit-3'd because the editor build output is Library/com.unity.addressables/aa/<target> per Addressables.LibraryPath (Addressables.cs:523) - Assets/StreamingAssets stays empty by design until the player build copies it; guard now asks Addressables.BuildPath itself) moves BOTH lines to v1.0.9-dev.13; the Android-truth hop (run 50771237038 GREEN with Empire_7B proven in the player catalog, but the APK arrived as a per-ABI FOLDER and game-ci docker silently dropped the custom NIGHTLY_KEYSTORE env - keystore now rides the documented UNITY_ANDROID_KEYSTORE_* whitelist + decoded file pre-step, arm64-only single APK, and the .nightly package id is PROVEN in the built manifest) moves BOTH lines to v1.0.9-dev.14; the workflow-parse hop (GitHub 422 refused the push-then-dispatch: secrets.X is not a legal step-if named-value - keystore condition now rides the step env, and the builder keystore vars collapse to empty without the secret so forks keep debug behaviour) moves BOTH lines to v1.0.9-dev.15; the keystore-truth hop (run 50793662843: single arm64 APK + .nightly id PROVEN, but the APK cert said CN=Android Debug - a step-if cannot read its own env so the decode step silently skipped, AND game-ci never applies UNITY_ANDROID_KEYSTORE_* under a custom buildMethod; NightlyBuild now applies those whitelisted envs itself and the decode gate rides job env) moves BOTH lines to v1.0.9-dev.16; the sibling-file keystore hop (run 50797276246 proved the four UNITY_ANDROID_KEYSTORE_* envs NEVER cross into Unity's container - each appeared once as step echo, NightlyBuild read empty, APK cert still CN=Android Debug - so the workflow now drops keystore+password as nightly.keystore/.pass into the tree and NightlyBuild applies them itself, probing CWD AND the real project root) moves BOTH lines to v1.0.9-dev.17; the fail-loud keystore hop (run 50803010401: sibling files applied per log, but the CERT secrets in GitHub carried a password that never opened the keystore - Unity swallowed it and debug-signed anyway - so NightlyBuild now pre-opens the PKCS12 with the pass file via X509Certificate2-by-reflection and aborts the build on any credential mismatch; fresh round-trip-verified keystore v2 in the secrets) moves BOTH lines to v1.0.9-dev.18; the legacy-PKCS12 hop (fail-loud fired as designed on run 50806025777 and caught it BEFORE shipping: Unity Mono 5.11 cannot read JDK25-made PKCS12 - "Input data cannot be coded as a valid certificate", reproduced locally with Unity's own mono binary; keystore v3 is openssl-made PBE-SHA1-3DES/macalg sha1, Mono-open + base64-round-trip byte-identical, secrets replaced; error log now unwraps TargetInvocationException) moves BOTH lines to v1.0.9-dev.19; the persist-before-build hop (run 50811552203: Mono opened the v3 keystore and the setters ran, yet the cert stayed debug - the player build RELOADS the domain and RE-IMPORTS ProjectSettings.asset from disk one second later, so keystore values now go through AssetDatabase.SaveAssets() before BuildPipeline) moves BOTH lines to v1.0.9-dev.20; the local-release-tooling hop (ReleaseBuild.Build entry + build_all_windows.ps1 rewritten for release targets - official id, project keystore, fail-loud when the release keystore is missing, OSX auto-skipped on Windows, -UnityVersion picker) moves BOTH lines to v1.0.9-dev.21; the JKS hop (run 50816409006 falsified the persist theory: applied+saved Mono-openable OpenSSL-PKCS12 yet Unity debug-signed a fifth time - keystore v4 is JKS, the era-native format, keytool-verified runner-side in the decode step and NightlyBuild recognizes the 0xFEEDFEED magic; a new CI-side gate keytool-checks every finished APK and turns the job red on debug or missing signatures forever) moves BOTH lines to v1.0.9-dev.22; the project-root-output hop (T. first local release run: "no output dir" - Unity cds into the PROJECT itself, players land in <ProjectDir>\Build, never where the process was started; ReleaseBuild now anchors on Assets/ parent like the CI layout always proved, script accepts either location) moves BOTH lines to v1.0.9-dev.23; the runner-signs hop (sixth debug-signed green build with JKS run 50821639914 caught by the keytool gate BEFORE upload - Unity 2020.3 ignores PlayerSettings keystores in CI in EVERY format tried, so the workflow now RE-SIGNS the finished APK with Android apksigner and the same tool verifies the nightly cert; Unity no longer owns the signature at all) moves BOTH lines to v1.0.9-dev.24; the sign-every-abi hop (run 50844773494: apksigner hit AccessDeniedException replacing Unity root-owned output - runner now chowns the Build dir first, and the step signs EVERY apk in the split-ABI folder instead of only the first) moves BOTH lines to v1.0.9-dev.25; the nul-safe loop hop (run 50850480265: for-loop word-split the space in "Imperial Admiral.<abi>.apk" - find -print0 + read -d now) moves BOTH lines to v1.0.9-dev.26; the local re-sign hop (official v1.0.7 apk found debug-signed - build_all_windows.ps1 now re-signs every apk with apksigner + release keystore and DN-compares against the keystore cert before zipping) moves BOTH lines to v1.0.9-dev.27; the one-game hop (T. 22.12.: nightlies ship the RELEASE package id and are signed with the release keystore via GitHub secrets - nightly<->release crossings never lose a save again; the CI gate DN-compares against the keystore certificate dynamically, NightlyBuild reads the alias from a sibling file) moves BOTH lines to v1.0.9-dev.28; the keystore-path hop (T.'s real user.keystore sits in ProjectSettings/ - where Unity's UI resolves relative names - while ReleaseBuild+ps1 probed only the project root and would false-abort on it; both now resolve ProjectSettings-first, Roslyn COMPILES) moves BOTH lines to v1.0.9-dev.29; the page-truth hop (nightly release-page text now states the one-game reality + the one-time uninstall for <=v1.0.8 debug-signed installs, and BUILD_lokal.md carries a release-cut checklist demanding that note until the last old install ages out) moves BOTH lines to v1.0.9-dev.30. RELEASE AKT 22.12.: BOTH lines to plain v1.0.9 - the signing-key release: official apks <= v1.0.8 were debug-signed (packaging bug found 21.12., root cause: Unity 2020.3 silently ignores PlayerSettings keystores whose relative path leads nowhere / silently debug-signs in CI), v1.0.9 is the first official apk carrying the project keystore certificate (key recovered + signed + DN-verified end-to-end via the keystore-keycheck workflow); nightlies already ship the release package id and this same key (one-game law), so after the ONE uninstall+reinstall this version requires from <= v1.0.8 installs, every future nightly<->release crossing keeps saves; AndroidBundleVersionCode 1->2 alongside. The next dev hop on main resets this line to v1.0.10-dev.1 (executed, P82 25.12.: Klartext-Panel v2 - Popup umbaute auf Ein-Punkt-pro-Satz (Aktivierung/Befehl/Primärziel ohne Kopf-Zeile), Planplatz-Zahl ehrlich benannt ("laut Plan Platz N"), Missionsziel als Vermutung ("werden vermutet"), Umkehrung nennt die gewinnende Vorrangsregel beim Namen (ordRule*), Rollen-Klausel nur bei fremdgewählter Doktrin, Rohwerte (Muster-Wurf/Rang/Risiko/Fokus-Score) auf den forensischen Log-Kanal, Erklärzeile-Default AN; six panel commits 25.12. rode the plain v1.0.9 line WITHOUT a bump (P35 deviation, recorded honestly here - the badge and the stamp lagged through the whole panel tranche); the raw-value seam fix (line 373 of MECHANICS) and this reset close the tranche. dev.2 25.12.: AP-Baum-Klartext - Bewegungsregel einmal statt zweimal pro Baum, Verbrauchssatz in der Befehlsfrage, Elite-Preamble gebündelt, Notfall-Absatz komprimiert (Engine-Gesetzeswörter wörtlich erhalten), Ability-Zeile gekürzt; ~40% kürzer (Baum aus dem Panel-Playtest 1016->616 Zeichen); OfficerTextGate drei strukturelle Pins auf die Dedup-Form gesetzt (Kommentare dort); dev.3 26.12.: Doku-Hop P83 - Wiki-Gesetz "Each rule stated once", BUILD_lokal Nightly-Refresh-Gesetz, Slop-Audit + Tripod-Doppelpunkt, Blockierer-Fallback in den letzten vier Angriffs-Keys, Notfall-Definition in die Notfall-Zeile (Text-Trankt 0331ea4c..9a4b64f8).; dev.4 27.12.: P84 objective-actor credit goes causal-only (Shyla-Dauerziel, 7 vectors re-recorded + 4 new pins) UND P85 tactical deployment economy printed-rules-only (fixed +threat-level income, no mode roll, no deployment-modifier writes, DM row hidden, danger-doubling off) - beide aus T. Playtest 27.12. (Player.log CORE12+JABBA14). dev.5 27.12.: P86 engagement freshness (a credit carries in R and R+1, expired from R+2 unless re-earned; OverlordFocus.EngagementFresh, harness section engagement_fresh.json) UND das dynamische Beschaffungspopup (ranked lane uncapped, sequential budget law, runs of >2 ride the Onslaught scroll grid). Honest record: the P84/P85 hop carried THIS line to dev.4 while the stamp stayed dev.3 (P35 half-deviation) - this hop moves BOTH lines to dev.5.) RELEASE ACT 27.12.: BOTH lines to plain v1.0.10 - the printed-rules deployment release: P84 causal-only objective-actor credit (the playtest Shyla-Dauerziel fix), P85 fixed tactical round income + no mode roll + no deployment modifier (the IC2 deployment layer is OFF in tactical missions; T.: "Wir halten uns an die Referenzregeln"), P86 engagement freshness (a credit carries in R and R+1, re-earning keeps an honest worker targeted) + the uncapped dynamic procurement popup (>2 ranked actions ride the Onslaught scroll grid); riding along since the signing release: the P80-P83 tranches (mission-draw usefulness gate, Klartext panel v2, the 25.12. text dedup/emergency/blocker/keep-tree work). AndroidBundleVersionCode derives 10010 by law. The next dev hop on main resets this line to v1.0.11-dev.1 (executed, P87 27.12.: Primärziel mit Angreifbarkeits-Vorfilter - Reichweiten-Partition Block A/B/C ueber der Bedrohungskette im ORD-Rang ab rung 4 (REF S1-S3 bit-genau alte Kette, Gate-Pin p87_gesetz_gated_rung_klein_4), Vergeltung vom Spitzen-Slot zum Oekonomie-Zuschlag (Fakt +10, Maske +5 - B5; ReactionOrder-R1 unberuehrt), Ballung +5/Angriff dieser Runde UNGEDECKELT (B7) mit Runden-Reset und Held-Reset auf 0 beim Wund-Flip (B4), Zaehlregel nur nachweislich-angreifbare Endziele (B6), sechs Handverifikations-Vektoren, 44 Altfaelle zahlgleich, Grundzeilen ordFocus* in 11 Sprachen); dev.2 27.12.: Ballungs-Gewicht +5 -> +12 pro Angriff (T.-Direktive, nur das Gewicht - Struktur, Resets, Zaehlregel und Vergeltungs-Gewichte unberuehrt; Pin p87_ballung_hebt_wundpaar erwartet 41/3); dev.3 28.12.: P88 Zielwert-Gesetz (T. Entscheide 27./28.12., CONCEPT_zielwert_leben_verteidigung_v2 B1-B3): Verwundet halbiert den Zielwert statt zu verdoppeln (symmetrische Umkehr, pauschal in eliminate/attrition); neue Verwundbarkeit F = Anker/Z mit Z = gedruckter Lebenswert + Lebens-Boni/Abweichungen + Block-Erwartungswert der gedruckten Verteidiger (schwarz 4/3, weiss 1; Karten-Zeilen, sonst inert); Anker 40/3 = Mediane Z des 21er-Grundrosters (Konzept-Korrektur: gedrucktes Leben liegt auf der 10..14er-Skala, nicht bei 6); P44-Faktor H/(H+delta) raus aus der Bedrohung - der Lebensbonus wird nur noch ueber Z bepreist (M20-Doppelzaehlungen-Lektion), HealthKillFactor lebt nur als Schadensterm des Wund-Chips (M22/M24 unberuehrt); Vergeltung +10/+5 und Ballung +12 reiten innerhalb der Klammer vor W x F; 24 Felder in 16 Goldvektoren record-published und unabhaengig handnachgerechnet (null Rangwechsel in allen 21 Fallordnungen; Siegerwechsel-Pin m11b_equal_threat_investment_tie: Murne mit +3-Ruestung raemt hinter Fenn bei gleicher Bedrohung), Harness 48036 Checks ALL PASS, Vollkompil 295/10 rc=0); dev.4 28.12.: P88-Nachschlag aus T.'s Verifikation: der Verteidiger-Pool ist wundunabhaenglich (kein Held tauscht im Wundzustand Wuerfel, Maximalleben gleich - alle 21 Karten bestaetigen es; der Wundseite-Zweig in der Verwundbarkeit war tot und ist entfernt, weisse Wuerfel sind Identitaet kein Wundmarker), und der Finisher-Rest in Schluessel 4 (Gleichstand kartenloser Profile) kippt auf gesund-zuerst - Pin deny_proxy_fallback umsortiert (Han, Fenn, verwundeter Gaarkhan zuletzt), Proxy-Verweigerung unveraendert; Harness und Gates ALL PASS); dev.5 28.12.: Wund-Faktor 1/2 -> 1/3 (T.-Direktive nach Gegenprobe: ein doppelt beschossener Verwundeter blieb bei der Haelfte dank Ballungs-Zuschlag vorn - der Rueckzug greift jetzt tiefer). Sieben Zielwert-Felder der Goldvektoren skalieren exakt x2/3; Pin p87_vergeltung_zuschlag_rang_vier kippt in der Reihenfolge (der verwundete Gaarkhan mit Vergeltung faellt hinter den gesunden Han Solo - exakt die von T. gewollte Wirkung); Harness und Gates ALL PASS); dev.6 28.12.: Zuschlag-Gewichte auf Klammer-Skala (T.-Beschluss Variante A nach Skalen-Rechnung): Vergeltung +10/+5 -> +2 Fakt/+1 Maske, Feuerballung +12 -> +1 je Angriff - die alten Gewichte waren das 4-10-fache der typischen Bedrohung (0,5..3 Schaden/Runde) und uebertönten alles; Pins p87_ballung_hebt_wundpaar (110/207) und p87_vergeltung_zuschlag_rang_vier (170/207) handnachgerechnet und neu gepinnt, Fall-Kommentare dokumentieren die gekehrte Wirkung; Harness 48036 Checks ALL PASS, Gate ALL PASS); dev.7 28.12.: Vergeltung weiter herunter (T.: "die Vergeltung ist mir noch zu hoch") - Fakt +2 -> +3/2, Maske +1 -> +3/4, exakte Brueche im Rational-Term (Ballung bleibt +1); einziger Pin-Effekt p87_vergeltung_zuschlag_rang_vier: verwundeter Fakt-Schuetze Gaarkhan traegt (5/6+3/2) x 1/3 x 20/23 = 140/207 (Handrechnung deckungsgleich, Reihenfolge unveraendert); Harness und Gates ALL PASS); dev.8 28.12.: P89 Volle Umstellung ohne Tempo (T. nach drei Beispieldurchlaeufen Sichern/Hinhalten: Zielwert-Kette vs. Läuferwert, dann "Mache bitte die volle Umstellung ohne tempo") - Sichern und Hinhalten verlassen das M16-Prozentgesetz, alle vier Posturen teilen EINE Oekonomie Rang = W x F x (B + Zuschlaege), B = gedruckter Schaedigungs-EV (Karten-, Kurations- und Basis-Zeilen gleich); W und F gelten ueberall (D5 Renn-Only-Tor gefallen); die Vergeltungs-/Ballungszuschlaege reiten erstmals auch bei Sichern/Hinhalten auf ihrer kalibrierten Skala (auf der Prozent-Skala 34..100 waren +3/2/+3/4 unsichtbar); Tempo ist kein Wertterm mehr - die Laeufergeschichte tragen die Slots (Missionsziel-Akteur, Achse, Wachzone, Reichweiten-Partition); RunnerThreat/MobilityTier nur noch Gesetz-Geschichte, Laeufer-Operand-Keys ueberall inert; 18 Faelle overlord_focus + 1 Vektor axis.json neu gepinnt, jede Zeile handverifiziert gegen die echte Karten-Haerte-Tabelle (m11d: (47/12+8)x40/39=110/9; m15: Biv mit Item315 +3 Leben -> Z=52/3 -> F=10/13 -> 35/39); Harness 48036 Checks ALL PASS, Gate ALL PASS); dev.9 28.12.: P89b Erklärtext auf den Zielwert (T.-Frage "steht der neue Rankingwert auch im Erklärtext?" - nein, das Popup zeigte nur die Grundbedrohung): Erstzahl des Panels jetzt der Zielwert (ordRankTotal), neue Verwundbarkeits-Klausel (ordRankHardness, nur bei F != 1), Grundbedrohungs-Zeile = "Grundlage des Zielwerts"; Nebenfund: drei P88-Aera-Gesetztexte waren unübersetzt und behaupteten noch das alte x2 (focusWounded, ordFocusBasisEconomy, ordRuleEconomy) - alle auf die Drittel-Regel gezogen; Läufer-Rechenzweig ordThreatCalcRunner samt Key aus allen 11 Sprachstores entfernt; Harness 48036 ALL PASS, alle Gates ALL PASS.; dev.10 28.12.: P90+P91 aus dem Playtest „Weißes Rauschen“ (HOTH9-Log 28.12.): P90 Missions-Mod-Gate – DeploymentGroupOverride.ShowModVisible() blendet die Missions-Modifier-Zeile (Slicer-Offiziere „+1 {F}“, authored showMod) in Tactical-Missionen an allen vier Anzeigestellen aus (P85-Familie: Referenzregeln, nicht Cheating-Regeln; Legacy bit-identisch, Daten unangetastet, Unterdrückung wird geloggt); P91 Wachzonen-Vollflächen-Null-Law – deckt die kritische Sektionenmenge alle Sektionen des Graphen ab, bleibt der Wachzonen-Schlüssel AUS (auf der Ein-Sektionen-Map ist „Held im Objektbereich“ allzeit wahr, die HELD-Regel kann nie lösen); ehrlicher Text „im Bereich des Missionsobjekts“ in Core-Reason und ordFocusWachzone/ordFocusBasisWachzone aller 11 Sprachstores; Bridge-Forensik |wzFullCover=1; neue Pins sd_wachzone_fullcover + law.wz_fullcover_*; Runde-5/6-Befund derselben Log: Spar-Regel trägt 4 Bedrohung in Runde 6 zum HK-Kauf 8/10 – kein Fehler, kein Fix; Harness 48043 ALL PASS, Vollkompil 295/10 rc=0, alle Gates ALL PASS.; dev.11 28.12.: P92 Wachzonen-Polaritätsgesetz (T.-Direktive 28.12., Gegenlesung zu dev.10 aus demselben Playtest: „Die Rebellen haben keine Missionsziele, an denen sie arbeiten – das Imperium muss an den Missionszielen arbeiten; die Sektionszahl ist dazu gleichgültig“). WorldEventVector.WachzonePolarity(objective, objectiveForEmpire) leitet aus der GEDRUCKTEN Missionsanweisung + ihrer Perspektive (M23: alle Kampagnen außer Empire drucken die rebellische Aufgabenliste) ab, wer am Objekt arbeitet: „Verteidigt die Sicherheitskonsolen“ (HOTH9, wörtliche Feedzeile) heißt in einer rebellischen Kampagne: die Rebellen verteidigen, das Imperium stürmt → „jagt“; eine Anweisung, die dem Imperium ein Objekt zum Schützen gibt (protect-Verb im Imperial-Auftrag, oder ein Arbeits-Verb des Rebellen) → „schuetzt“; nicht ableitbar → „neutral“ = Kanon (Null-Law). Eigene EN+DE-Stamm-Vokabelliste (der Playtest-Feed trug die lokalisierte Zeile – DE-Stämme sind hier Gesetz, nicht Nachtrag); protect-Verben schlagen work-Verben; die geteilten DerivePosture-Vokabellisten bleiben unberührt (Ökonomie-Lane = separate Karte). Bridge-Gate: „jagt“ → LastWachzoneSections=null – Wachzonen-Schlüssel, WachzoneHeroFor, PostureClamp-Ankerbein und Fokuszone schweigen, das nackte Jagd-/Vorrückgesetz regiert; Plan-, Ziel- und Reaktionszonen lesen weiter die volle kritische Menge (eine angreifende Mission rückt weiter auf ihr Objekt vor). P91-Vollflächen-Null-Law zurückgebaut (falscher Hebel; Textkorrekturen, Core-Reason und ehrlicher Text bleiben). Bridge-Forensik |wzPolaritaet=<wert> erzählt die Entscheidung; Fixture sd_wachzone_fullcover → sd_wachzone_objektangriff (leere kritische Menge, Readout bitgleich OFF); 10 neue Pins law.wzpolar_* (Anker: die wörtliche HOTH9-Feedzeile). Harness 48053 Checks ALL PASS, Vollkompil 295/10 rc=0, alle Gates ALL PASS. dev.12 28.12.: P93 Polaritaetsgesetz fuehrt jetzt auch die Oekonomie-Lane (T.-Vorschlag 28.12., Playtest 'Weisses Rauschen' Runde 2: die stuermende Seite kaufte rundenlang Verteidiger-Figuren, obwohl die gedruckte Missionsanweisung ihr den Sturmangriff aufgibt - die Oekonomie-Lane las weiter die Roh-Vokabel: EN-Text traf die protect-Vokabel, die lokalisierte DE-Zeile verfehlte die EN-only-Listen und fiel aufs Uhr-Gesetz, beides mündete in defend-Postur mit Rueckkaufs-/Groessenprioritaet. Fix = EINE Wahrheit: WachzonePolarity == "jagt" => eliminate in DerivePosture, zwischen dem Achsen-Gesetz und der Vokabel-/Uhr-Kette (der Doctrine-Layer liest view.Posture - ein Fix, alle Konsumenten: Doktrin, Beschaffung, Klartext). schuetzt/neutral = exakt die alte Kette (Null-Law); geteilte Vokabellisten unangetastet. Ehrliche Kanondebatte: 34 Canon-Zeilen in 4 Fixtures bewegt, Diff-Beweis = exakt das posture-Token; die zwei M8-Pins 'protect schlaegt die Uhr' leben mit objectiveForEmpire=1 auf der Imperial-Seite unveraendert weiter (ihre history-Hashes bewegen legitimerweise wegen der neuen Payload-Zeile); protect_mission umbenannt zu polarity_rebel_defend_to_hunt; neue Anker polarity_hoth9_de_line (wörtliche Playtest-Feedzeile => eliminate) und polarity_imperial_defend_stays (Spiegel => protect); WorldFeedGate 4 Zeilen neu + 2 Umbenennungen; Zweit-Engine m23_posture_verify.py wortgleich portiert (rows=45 fails=0). Harness 48073 Checks ALL PASS, Vollkompil APP 295/TESTS 10 rc=0, alle Gates ALL PASS. KORREKTUR-Anmerkung 28.12. (P93-Nachlese, T.-Frage zur Erklärzeile): Die dev.11-Commit-Message bewarb eine Popup-/Panel-Erklärzeile samt Key wzPolarityChase - dieser Text wurde nie eingecheckt; Forensik: Begriff und Key in keinem Commit der Historie, die Message verspricht mehr als der Commit hält. T.-Beschluss 28.12.: 'Nein, nicht einbauen. Ich will so einen Satz nicht sehen.' Es bleibt dabei: kein Erklär-Satz für eine per Gesetz stille Lane; Maßstab ist allein, dass die Logik korrekt ist und die Wachzone nicht aktiviert wird, wo sie keinen Sinn macht - das leisten P92 (leere kritische Menge => alle vier Konsumenten stumm, Pin sd_wachzone_objektangriff bitgleich OFF) und P93 (jagt => hunt-Postur, Beschaffung kauft angreifend). dev.13 29.12.: P94 Schichten-Polaritaet (T.-Idee + Rulings 29.12.) - die gedruckten Missionsregeltexten (Text-Box-Briefings, runtime-gesammelt in MissionStart.missionRules + Resync) lesen, wer am Objekt arbeitet: WinClauseWorker (Gewinn-/Verlustsaetze, Seite+Objekt-Change, Combat-Grenzen, berechtigte change-Verankerung), 1b ObjectiveActorWorker (nur wenn Schicht 1 schwieg; Kampfziel-Falle CORE26 gemessen), B2 Ability-Worker (T.-Empire-13-Ruling: Imperium-Akteur + lebendes Objekt + explizite Angriffslaehigkeit ohne Negation => jagt; Tueren-/Objekt-Statzeilen wie Hoth 13 bleiben stumm) - fiber das verbreiterte P92-Wortgesetz (investigate/interrogate/locate/find/release + DE-Staemme), attack-priority ueber allen Schichten, Null-Law: ohne missionRules bit-identisch. Zweit-Engine p94_layer1.py: Vokabel-Paritaet EXAKT, Entscheidungs-Paritaet 138/138, GT jagt 29/29 (altes Wortgesetz: 17/29), 0 von 87 schuetzt-Zeilen verletzt, 175 simulierte Verlauf-Entscheidungen null Postur-Widerspruch. Ein disclosed Canon-Flip: m23_empire_verbless_clock_stays_stall -> m23_empire_workverb_clock_storms (stall->eliminate, Praeamisse verbless existence nicht mehr), 3 Diff-Zeilen, 448 Altfaelle bit-identisch. Harness 48073 ALL PASS, Vollkompil APP 295/TESTS 10 rc=0. dev.14 29.12.: P94b T.-Ruling hart englisch parsen - G7-Injektion zeichnet das englische ShowTextBox-Original ins GUID-Ledger TranslationController.EnglishTextBoxTexts (erste Injektion gewinnt, P34-A1-sourceText-Law), CollectMissionRules liest Gesetzmaterial jetzt in allen elf Sprachen wortsicher auf dem authorisierten Englischtext; DE-Staemme bleiben Ledger-Fallback. Kein Canonvektor bewegt, Harness 48073 ALL PASS, Vollkompil APP 295/TESTS 10 rc=0. dev.15 29.12.: P95 T.-Einwand zur Objektzeile - Paar-Cache EnglishOfLocalizedObjective an denselben Chokepoints (startingObjective-Zeile + G3 short/long, erste Aufzeichnung gewinnt); Feed fuehrt objectiveEnglish in MissionStart/ObjectiveChange/Resync, DerivePosture und Wachzone-Polarity lesen authorisiertes Englisch (heilt die alt-eingebaute Luecke, dass die rein-englischen Schutz-/Angriffs-/Stillstand-Listen in fremdsprachigen Spielen lautlos nie trafen), Anzeige und Helden-Namensabgleich behalten die Spielersprache. dev.16 29.12.: P95b Playtest-Fehler behoben (HOTH9-Log) - missionRules und objectiveEnglish fehlten in der Wortliste WorldEventFeed.PayloadKeys, Validate warf, der Poll verschluckte MissionStart und ObjectiveChange komplett: Polaritaet blind, Blockierer am Objekt. Beide keys jetzt registriert UND der Guard-Fixture-Fall p95_vocab_hoth9 (objektivdeutsch + englisches Gesetz, posture=eliminate festgenagelt) traegt sie durch die Harness-Validierung - die Player-22-Lehre galt, aber die Fixture fuehrte die keys nie. Harness 48083 ALL PASS. Kein Canonvektor bewegt, Harness 48073 ALL PASS, Vollkompil APP 295/TESTS 10 rc=0. P96 dev.17 29.12. Polaritaetsgesetz auf der Doctrine-Schiene (T.-Ruling 29.12., zweiter HOTH9-Playtest nach dev.16): die Doctrine-Layer ignorierte die Polaritaet - MissionPosture() entschied allein "Terminal auf Brett => defend", die Lage-Zielschiene setzte goal-Stickpaare ohne Rucksicht auf die gedruckte Richtung, und die Panel-Zeile "Helden werden am Missionsziel vermutet" behauptete Druck, den die Regeln verneinen. Neues Core-Gesetz (Doctrine, rein, handgepinnt): PolarityGatePosture kehrt die Terminal-Strukturpostur defend NUR bei jagt auf hunt (es gibt nichts zu bewachen und nichts zu blockieren, wenn die Rebellen die Verteidiger sind; schuetzt/neutral/kein Urteil = bit-identisch, Null-Law; der Ally-Zweig der Postur ist ein anderes Faktum und bleibt ungegate); GoalKeysSuppressed unterdrueckt bei jagt die Kritische-Sektionen-Zielschiene (Fluchtzonen-Leitung bleibt eigen - der Wettlauf zum Ausgang ist auch bei Sturm eine echte Aktion). Nebenbefund behoben: die once-per-round Lage-Logzeile feuerte im Katalog-Aufbau MITTEN im Deployment und druckte halbleere Brett-Zahlen (dev.16: against_stall aus 1 Gruppe, die echten Wuerfe rollten ohne) - sie reitet jetzt die erste Aktivierung und zeigt, was die Wuerfel wirklich trugen; Forensik-Zeile postureGate terminal->hunt. 11 Cases / 13 Checks p96_polarity_gate.json (Anker: die wörtliche HOTH9-Feedzeile durch die echte Verdict-Schicht). Kein Canonvektor bewegt, Harness 48096 ALL PASS (48083 zahlgleich + 13 neu). P97 dev.18 29.12. goal-Druck nur bei Heldenbefund in der Zone (Karte t_58b649de, T.-Auftrag 29.12.: 'leg die Karte an und fix das auch'; P96-Nebenbefund): die goal_*-Schluessel zahlten +5 auf geminede Kritische-Sektionen-Zonen, OHNE JE NACH HELDEN ZU FRAGEN - der dev.16-Log trug goal_eliminate, waehrend zwei Zeilen weiter oben derselbe Feed alle vier Helden-Fakten an der Startzone auswies, und die Panelzeile 'Helden werden am Missionsziel vermutet' behauptete eine Beobachtung, die niemand gemacht hatte. Neues Core-Gesetz (Doctrine, rein, handgepinnt): HeroBelievedGoalZones haelt eine geminede Zone nur, wenn der Praedikat-Layer des Aufrufers einen Helden-FACT-Anker in ihr sieht - die Bridge fuettert SectionSpace.HeroSharpAt, das eine P63-Held-Gesetz, keine zweite Glauber-Schiene; null-Praedikat (kein Glauber-Layer, fuetterungslose Altform) laesst jede Zone durch, bit-identisch (Null-Law); die Fluchtzonen-Leitung bleibt eigen und ungegate (der Wettlauf zum Ausgang ist unter jeder Polaritaet und jedem Glauberzustand eine echte Aktion). Panelzeile ordCmdGoal reitet den goal_-Schluessel - Stille ohne Schluessel ist automatisch, kein UI-Key geaendert. 7 Harness-Vektoren p97_goal_belief.json, Anker hoth9_playtest_anchor = der Playtest-Bug selbst (Konsolen gemined, Helden-Fakten an der Startzone -> goal leer). Kein Canonvektor bewegt, Harness 48103 ALL PASS (48096 zahlgleich + 7 neu). P98 dev.19 29.12. goal-Druck dosiert nach Glaubenslinie (Karte t_da6c3cc9, T.-Entscheidung per clarify-Frage 29.12. nach P97-Nachlese: Deploy-Position ist eine Beobachtung, die der imperiale Spieler am Brett macht). Lücke: bei MULTI-Entry-Missionen (gedruckt 'die HÄLFTE der Helden hier' x2) führt der SectionSpace pro Held eine MENGE möglicher Sektionen, keinen Einzel-Anker, bis der erste Ring-Befund die Paarung auflöst (P63-Disziplin: nie Koordinaten); war eine Kandidatenzone das Missionsziel, schwieg das P97-Gate, obwohl die Hälfte der Rebellen dort stehen konnte. T.-Wahl: dosiert, nicht Voll und nicht stumm. Neues Core-Gesetz (Doctrine, rein, handgepinnt): SuspectGoalZones - eine geminede Zone mit ungeklärtem Multi-Entry-Kandidat (SectionSpace.HeroDeployCandidateAt: Menge >1, Held ohne jeden FACT-Anker - erste Sichtung tötet die Kandidatur, dieselbe Ledger-Wahrheit) und OHNE scharfen FACT zahlt suspect_<p> +2 auf der 40%-Glaubenslinie statt +5; scharfe Fakten zahlen zuerst, die Zwei-Zonen-Kappe ist geteilt; Null-Law doppeltes - null-Praedikat = leer, kein Glauber-Layer erzeugt keine suspects. Panel: neue Moeglichkeits-Zeile ordCmdGoalSuspect ('Nach ihrem Einsatz koennte ein Held noch am Missionsziel stehen', En-Kopie byte-exakt in 10 Stores, De uebersetzt, pre/post Fleet-Law assertiert), Fakten-Zeile ordCmdGoal ehrlich auf die Fakten-Stufe gehoben ('Am Missionsziel wurden Helden eingesetzt oder gesichtet' - deploy-fakt ist ein Fakt); Moeglichkeits-Zeile schweigt, wo die Fakten-Zeile spricht. Disclosed Canon-Zeilenbewegung: lage_key_count-Pin 12->15 (genau die drei suspect-Zeilen, jede Alt-Zeile bit-identisch, kein Konsumenten-Vektor bewegt). 7 Harness-Vektoren p98_goal_suspect.json. Harness 48114 ALL PASS (48103 zahlgleich + 7 neu, der eine lage_key_count-Fehlschlag auf dem Weg war die legitime Regal-Erweiterung und ist mit Kommentar nachgezogen), Gate ALL PASS, Vollkompil APP 295/TESTS 10 rc=0. P99 dev.20 29.12. Finisher-Gesetz ENTFERNT (Karte t_p99_remove_finisher, T.-Befehl nach HOTH9-Playtest-Log dev.19: 'Das Gesetz finisher_last haben wir verworfen... Entferne das Gesetz komplett!'). Ehrliche Chronik-Notiz: eine fruhere Verwerfung war NIE protokolliert - die Historie kennt nur die Weichzeichnungen P50/P51/P66; Entfernung ist heuteige Entscheidung. ApplySlotFinisher samt Aufruf, HardSlots-Eintrag, tags finisher_last+attack_window und der P50/P51-Angriffsfenster-Ausnahme raus: kein Rundenplan zieht die scharfste Waffe mehr ans Heck; Schaden-zuerst traegen weiter P67-Kaskade, P68-Todesurteil, P59-Verwundeten-Sprung; P55-Regelfakt ueberlebt mit umgekehrter Wirkung (fast tote schwere Waffe fuehrt an - Pin order_plan.p99.finisher_law_gone). ReactionOrder R2-Dritter-Arm finisherNear + LedgerAtThisRound als Totcode gefaellet. UI: ordActTagFinisher/ordActTagWindow aus 11 ui.json + UILanguage-Felder (P89b-OP), 11/11 Completeness PASS. WIKI-Kapitel 'The strongest shooter no longer waits' ersetzt durch 'The heaviest gun is never saved for last (December 29)', 40 Laws zahlgleich. Disclosed Canon-Bewegung (jede Zeile handgeprüft): order_plan.json 16 S4/S5-Faelle + 2 trace-Vektoren (Heck-G0 zurueck auf Effizienz-Rang), reaction_order.json rc_pattern_stability (basis+why-Ziffer) + rc_tie_break (basis), section_consumers.json sd_wachzone_bedrohung (rung4-basis-Ziffern +1, Auswahl-Gesetze zahlgleich); Fixtures attack_window.json + SectionsAttackWindow.cs geloescht (-30 Checks). Harness 48084 ALL PASS (48114-30 geloeschte, 0 Canon-Faelle verloren), Gate ALL PASS, Vollkompil APP 295/TESTS 10 rc=0, taboo 12/12. RELEASE AKT 29.12. v1.0.11: beide Zeilen auf kahl v1.0.11 (Strict-Tag bleibt dem Release-Akt vorbehalten, P35-Zwei-Zeilen-Gesetz; der naechste Dev-Hop auf main setzt wieder auf v1.0.12-dev.1). Inhalt: 22 Commits seit v1.0.10 = P87 bis P99 - Zielwert-Gesetz (P88), eine Oekonomie fuer alle Posturen (P89), Polaritaetsgesetz ueber Beschaffung+Wachzone+Doctrine mit englischem Original-Lesart (P90-P96, Feed-Key-Fix P95b), goal-Druck nur bei Heldenbefund (P97/P98), finisher_last komplett entfernt (P99). Kern des Releases: ein echter Logik-Fehler - die Mission wurde in der Falsch-Polaritaet gelesen (Lokalisierung vs. englische Schluesselwortliste), daraus abgeleitete Fehlbefehle (Verteidiger gekauft, waehrend angegriffen wurde). Release-QA: Harness 48084 ALL PASS, Gate ALL PASS, Vollkompil APP 295/TESTS 10 rc=0, taboo 12/12, gen_whats_new --check UP TO DATE. P100 dev.1 29.12. (nach Release v1.0.11): Loth-Katze (Elite) DG061 Datenfehler - Sprach-Overlay schrieb surges '{B}: +1 {H}' statt des gedruckten '{B}: +2 {H}' (Karte-Ueberschreib-Gesetz: Overlay gewinnt ueber CardData, deshalb zeigte die App +1 und der Planer rechnete +1; CardData-Raw-Lane war immer korrekt, 4 Stores (Es Fr It Pl) ebenfalls - Beleg fuer gedrucktes +2). Fix in den 7 falschen Stores (Br De En Hu Nl No Ru), je genau 1 Zeile, Parse-Beweis, Basis-Karte DG060 (+1, korrekt) unberuehrt. Harness 48084 zahlgleich ALL PASS (Canon haengt nicht an der Overlay-Surge-Lane), Gate rc=0, Vollkompil 295/10 rc=0, taboo 12/12.\n\tP101 dev.2 29.12. Landen am gedruckten Eingang (T.-Auftrag 29.12. nach HOTH11-Playtest Kenne deinen Feind: die AI stellte Runde 2 links auf, obwohl die Missionsbeschreibung selbst die Tuer zum Kommandozentrum nannte - where Ivan Talos is; versteckte Objekte waren fuer die DP-Anker unsichtbar, bis sie aufgedeckt sind = zu spaet zum Abfangen). Drittes liveWhen always (DeploymentAnchors.AnchorLive phasenblind true; unbekannter Wert bleibt Fail-open active): der Miner gibt einem SICHTBAREN type-6-Tuer-Anker eine eigene Zeile, wenn das Missionsziel bei Start versteckt ist (active-Polaritaet + authored isActive=false) UND der getextete Tuertext den Ziel-Namen nennt. Nennungsbasiert, nie Naehe - Kalibrierung 29.12.: Naehe-Anker haette 197 Zeilen inkl. BESPIN-Hinweisjagd mit inhaltleerer naechster-Tuere-Setzung erzeugt; die Nennungsregel liefert 7 Tueren in 4 Missionen, je ein gedruckter Eingang; Distanz-Screen: reale 16-26 mm gegen Schein-Treffer 168-399. Der Miner liest die LEBENDEN objectiveTriggers (die Tabellen-Kolumne ist 20.12-Abschrift; Nebenbefund OTHER13: authored isActive=true traegt das P20-Ziel, das Trigger-Skript feuert aber isCompleted beim Schalter-Flip - completion-by-activation, Zeile bleibt inactive). Kern-Verbraucher unveraendert (LoadAnchors ruft pro Eintrag einmal AnchorLive - always lebt immer, die hidden-Zeile behaelt ihr P20-Moment); 598->605 Zeilen, 0 Bestellungen veraendert (reiner Plus-Diff), HOTH11 1->2 Zeilen (Talos active + Door 1 1020,1000 always). WIKI-Kapitel The briefing door is a target too (December 29) unter Laws of deployment (41 Laws). Pins: 4 Fixture-Faelle anchor_live_cases (8->12: always phasenblind pending+open, parse always + case-insensitive) + 8 Shipped-Pins shipped.hoth11.* (rowCount 2, Tuer-GUID auf echter Map data-exists, Pos+Sektion, hidden-Zeile bleibt active). Harness 48098 ALL PASS (48084 zahlgleich + 14), Gate ALL PASS, Vollkompil 295/10 rc=0, taboo 12/12. P102 dev.5 01.01. FORM CARDS - HoteE Gestaltwandler, A+B+C (T.-Auftrag 01.01. nach Bespin-Playtest: "Die Formkarten ... Powertoken managed der menschliche spieler. Dann setze A+B+C um. Mit dem von dir nachgewiesenem Timing."): Gedruckte Shape/Shift-Faehigkeit statt GlowPuff-Form-Union in der Karten-Lane (DG053/054/055, 11 Stores: En+De uebersetzt, 9 EN-Kopien; FormCardsGate 216 Checks nagelt Print-Lane + locale-invariante Maschine-Felder). B: FormPrompts - Shape bei JEDEr Aufstellung (Deploy-Chokepoints, nach den Deploy-Meldungen, Dedupe), Shift am RUNDENANFANG (IncreaseRound, vor der ersten Aktivierung - printgetreu UND konsistent: der Rundenplan Schaden-pro-Runde rechnet danach mit den echten Werten; Antwort wirft den Cache-Plan via InvalidateFormPlan; Runde 1 fragt nur Shape, dokumentierte Begruendung). UNIQUEITY: Forms anderer lebender Gruppen grau '(in Gebrauch)', Skip-Buttons fuer das gedruckte 'may'; Form-Zustand auf DeploymentCard.activeFormCardId (save-persistiert, alte Staende = formlos). Kartenpanel zeigt die gehaltene Form (Faehigkeiten/Surges/Accuracy, formShown-Key 11/11). C: FormLaw (Core, rein) ueberlagert die Record-Lanes - Surges (Form-Box zuerst), '+N Accuracy' KwAcc-Token, Rifleman Rot->Blau im Pool, Fleet auf das Speed-MP-Budget, PriorityTarget-Token; PriorityTarget wirkt im zentralen Angriffskonzentrat Focus.AttackGeometryOk (Figuren blocken die Sichtlinie NUR fuer diesen Angreifer nicht; Waende/Tueren bleiben). Conspire: kein Token-System - der Mensch fuehrt die Power-Token (T.-Ruling), gelbes Wuerfeln ohne Schaden hat keinen AI-Hebel. Null-Law: formlos == dieselbe Record-Instanz, Base-Karten unangetastet, Legacy-Modus bit-identisch; erfundene instructions.json-Formzeilen der OFF-Schiene als Follow-up markiert, nicht angefasst. Nebenbefund Behoben: 9 Stores hatten nach der Union-Entfernung LEERE Ability-Lanes (FR-User sahen 'keine Faehigkeiten') - EN-Print-Kopie nachgezogen, Parse-Beweis 11/11. Ehrliche QA-Panne beim Nachzug: Re-Indent-Slicing ass ein ']' und brach Br - repariert, alle 11 Stores parse-proof. Neue Harness-Sektion form_law.json (22 Handpins: Overlay, Null-Law-Identitaet, UNIQUEITY-Filter, FromRecord-Endwerte). Harness 48120 ALL PASS, Gate ALL PASS (FormCardsGate 216), Vollkompil APP 298/TESTS 10 rc=0. Lockstep ehrlich: dev.3/dev.4 waren Stamp-only-Hops (Konstante blieb dev.2) - diese Zeile zieht auf dev.5 und stellt beide Zeilen wieder gleich. P102b dev.6 01.01. DE-Print-Ruling + Form-EXPLAIN-Zeile (T.: "Einen DE Print habe ich nicht, da ich Heart of the Empire nur auf englisch besitze. Daher nimm dann einfach auch im deutschen die englischen Original Texte." + "Setze Punkt 1 auch um."): De-Karten-Lanes (form_cards.json byte-identische EN-Kopie, DG053-055 Shape/Shift-Paar im EN-Original) - Eigenuebersetzungen Gestalt/Wandler/Meuchlerdolch/Flink/Verschwoerung mit dem Ruling retired; FormCardsGate auf 11/11 Byte-Identitaet verstaerkt (216 auf 184 Checks, alle grin). EXPLAIN-Disclosure-Zeile FormExplainLine: nennt bei gehaltener Form NUR die Werte, mit denen die AI kaempft (Accuracy/Pool-Swap/Fleet/PriorityTarget); Conspire nie - Mensch-Tokens, kein AI-Hebel, nichts Vorgegebenes; Senator listet nichts (kein AI-Effekt) => keine Zeile statt leerer Effektliste. 5 ui-keys x 11 Stores (De-App-Text bleibt deutsch: App-UI ist kein Karten-Print). Invarianz: Zeile haengt an ExplainLevel != none UND gehaltener Form - formlos und Tactical OFF bit-identisch unveraendert. Harness 48120 ALL PASS, Gate ALL PASS (184), Vollkompil 298/10 rc=0, taboo 12/12. P103 dev.7 02.01. Sektions-Rehome (F1, CONCEPT_wachzone_sections_dengar, T.-Ruling 02.01. aus dem Doppel-Playtest 02.01.): Missionsdateien schreiben Terminal/Kiste/DP/Tuer ueberwiegend in die Fangkoerb-Sektion 11111111 (Start Section) - Wachzone, kritische Menge und DP-Distanz sahen darauf "ein einziger grosser Raum": Primaerziel meldete Arbeit an Orten, an denen nie einer stand, und Aktivierungs-Reihenfolgen liefen gegen die Brett-Wirklichkeit. tools/section_rehome_mine.py rehome bucket-authorisierte Objekte (terminal/crate/dp/door) in die benannte Sektion, deren KACHELN den Stand des Objekts besitzen: gewichtete Kachelwahl (T=120, Sieger muss Zweiten um Faktor 2 uebersteigen, Fangkoerb-Kacheln stimmen nie, mehrdeutig = Objekt bleibt im Fangkoerb - fail-closed, nie ein Ratewert); 917 Zeilen in 95 Missionen (terminal 37, crate 120, dp 636, door 124), shipped als Data/taktische_section_rehome.json (shape law wie taktische_mission_critical). Lesart-Gesetz (Core.SectionRehome, EIN Choke-Point SectionRehomeLive ueber Mission-file-Key): die Tabelle ersetzt NUR die Fangkoerb-Station, authorisiert benannte Sektionen gewinnen immer, fehlende Zeile = bisherige Lesung bit-genau (Null-Law). Saemtliche Entity-Sektions-Lesungen der Feed-, Bridge-, Anker- und Interior-Schiene (18 Stellen) plus die eigenen Sektions-Kopien der Minen-Zeilen (critical/door) laufen jetzt durch diesen einen Resolver - zwei Schienen, zwei Wahrheiten ueber ein Objekt sind damit strukturell ausgeschlossen; SectionTrust-Leser erhielten optionale rehome-Karte (null = alle Altdaten bit-genau). SectionRehomeGate nagelt die shipped Tabelle gegen die echten Missionsdateien (Zeile: Objekt existiert, ist dort noch bucket-authorisiert, Typ+Name stimmen, Home ist echte benannte Sektion derselben Mission; Census fest). Harness-Sektion section_rehome.json: 22 Handpins (Ersetzen, named gewinnt, fehlende Zeile, case-insensitiv, Junk-Wegfall, Null-Law, Minen-Zeilen lesen ueber dieselbe Karte). Canon 48120 zahlgleich + 22 neu, taboo 12/12. P104 dev.8 02.01. Versuchsfakt der Objekt-Betruetung (F2, T.-Ruling 02.01., P84-Aenderung): der Tastendruck auf ein objekt-kritisches Entity (ProbeAttempt, crit-Fakt aus der mined criticalEntities-Tabelle) ist ein Versuchs-Fakt, NUR fuer die Akteur-Schiene: Fenster offen -> direkte Kreditierung (VORRANG, obj:FACT-Anker), kein Fenster -> der naechste Flip kassiert (wie bisher, strikePending-Parallellaw); ohne crit stumm; RoundEnd begraebt, ObjectiveChange traegt ab (Phasen-Scope wie strikePending). Adapter liest das machine-Feld der ShowTextBox-Zeile und mappt ueber authored buttonActions zurueck zum Entity (Absagen und fremde GUIDs bleiben Null-Law; Resync-Zeilen ohne machine erzeugen keinen Versuch - Alt-Logs bit-genau). Disclosed: SectionSpace behandelt ProbeAttempt wie EntityInteract (Puffer-Gesetz) - der Versuch wird Praesenz-Fakt, 3c Eindringling feuert am Versuchsort (Pin sd_3c_probe_presence). Beweis: Harness 48202 ALL PASS (48142 zahlgleich + 60: 5 world_feed + 2 consumer Faelle, expects record-erkoren und Gesetz fuer Gesetz handverifiziert), WorldFeedGate 5 neue Zeilen ALL PASS, Zweit-Engine tools/p103_probe_attempt_verify.py rows=8 fails=0 (HOTH6-r8-Replay: Jyns Terminal-Versuch macht sie zum Missionsziel-Akteur), Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.8. P105 dev.9 02.01. Position auf dem dynamischen Anker (F3, T.-Ruling 02.01., RC4): kein neues Gesetz, nur die fehlende Datenleitung - der dynamische Sektions-Anker traegt jetzt die gedruckte Brettposition, wenn GENAU EIN lebendes objekt-kritisches Entity (MissionCriticalEntitySections = Positions-Zwilling von MissionCriticalSections, dieselbe Zeilen-Law: unswapped, Terminal/Token/Crate, data-exists, rehome-Zeile) die Sektion beansprucht; live-Lesart, dieselbe Einheit wie die DP-Kandidaten (P77-Lektion). Mehrdeutig/tot/kein Live-Read bleibt section-only (fail-closed, nie Schaetzung). Bestehende CompareScored-Distanzstufe (Sektion, tier 0, VOR zone/leash/fresh/seed - Quellennachweis Konzept-Reviewpunkt) entscheidet dann durch echte Distanz statt Seed-Band. Disclosed offline: 81 single-claim-Sektionen, alle 81 mit printed Position (data-exists-Untergrenze), 117 statisch mehrdeutig (Liveness-Filter laeuft zur Laufzeit, Untergrenze nie Obergrenze - HOTH3 Sektion 4). Beweis: Harness 48214 ALL PASS (48202 zahlgleich + 12: p105_r7_seedband [RC4-Pin: anchor=sec-Gleichstand, Seed->DP Strooper 1, record-erkoren+handgeprueft] + p105_r7_position_gewinnt [Handpin: Distanz 5/7/15, DP Green 3 gewinnt durch Gesetz, record-konform]), Zweit-Engine tools/p105_dyn_position_verify.py fails=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.9. P106 dev.10 02.01. Verwundet-Faktor zwei und ein halbes (F4b, T.-Ruling 02.01., D2): WoundedStrikeFactor = 5/2 als EINZIGE benannte Konstante der Messlatte; P54 Sterbefenster und (ueber seine Aufrufstellen) P68 Todesurteil-Ueberbau sowie das P59-Sprungtor lesen dieselbe Zahl - drei Schreibungen, eine Wahrheit. Qualifikationsschwelle von der Haelfte auf zwei Fuenftel des staerksten Feld-Groups; der Faktor sitzt auf der EIGENEN Seite, also springen MEHR Gruppen, nie weniger (Monotonie festgenagelt). Disclosed Flips genau zwei: reaction_order p54_low_ev_liftet_bei_zwoe_nfunftel (Sturmtruppen 13/6 gegen AT-ST-Paar 29/6: 65/12 >= 58/12 -> WS-Sprung, Handpin C#-Druck) und law.p59_weak_wound_jumps_at_two_fifths (Gruppe 13/3 vs 29/3); Gegengewicht neu: 10c-2 AT-ST-Trio 29/2, 65/6 < 29/2 bleibt stumm - Wunde allein hebt weiter nichts. Dengar auf dem r9-Feld unter beiden Lesungen eingefroren (5 < 6,5): sein Hebel ist F4a, offengelegt. death_sentence/attack_cascade zahlgleich. Zweit-Engine tools/p106_wounded_factor_verify.py rows=6 fails=0 (EVs aus den Kartendateien mit exakten Wuerfelflaechen hergeleitet: 13/6, 29/6, 2, 3/2). Beweis: Harness 48215 ALL PASS (48214 zahlgleich + 1 Grenzpin), Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.10. P107 dev.11 02.01. Wachzone-Frische-Fenster (F5, T.-Ruling 02.01., D1): eine Wachzone-Tatsache bewegt den Wachzone-Zielkanal nur in ihrer Runde und der naechsten (space.Round - 1); aeltere Tatsachen scheiden aus DIESEM Kanal - die P66-Permanenz bleibt in voller Kraft fuer das Raum-Ledger und alle anderen Schienen (3c-Eindringling, Vergeltung, Ledger lesen unveraendert; Pin p107_watch_fakt_r1_in_r3_verjaehrt zeigt 3cf-Zeile lebend bei leerem Wachzone-Feld). Unknown clock (Round 0) = kein Fenster (Null-Law). Probe VOR dem Umbau: null bestehende watchProbe-Vektoren betroffen, Kanon bit-genau (48215 zahlgleich); zwei neue Fenster-Pins (r2 drin / r3 draussen, Anker-Runde bleibt die authentifizierte). Zweit-Engine tools/p107_watch_window_verify.py rows=12 fails=0 (Fenster, Separation, HELD unveraendert, Supersede, r9-Schmerz-Replay: der StaPf-Rattenschwanz alter Maschinerie-Fakten faellt, ein frischer Probe drueckt). WIKI-Satz zur Zwei-Runden-Frische ergaenzt. Beweis: Harness 48225 ALL PASS (48215 zahlgleich + 10), alle Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.11. P108 dev.12 RANGIER-SKALA AUS DEM ECHTEN GEDRUCKTEN ANGRIFF (F4a, T.-Ruling 02.01. GO): Dice.AttackValue (BuildAttackStats-RAW: Wuerfel + Keyword-Zusatzwuerfel + Flachzugabe + exakter Surge-Verbrauch ueber die gedruckte Pip-Verteilung) ersetzt PrintedEv an der einen Trichter-Stelle WithEv (RankEvTotal, vormals PrintedEvTotal) und im FigurePayloadKey - fieldMax, Eff, Tie-Break, Sterbefenster, P59-Tor, Wachzone-Drohung reiten eine Skala; VillainOptions/Victory bleiben Angriffsoekonomie-Pins (disclosed). Live-Daten-Bug mit gefixt: SetCardTranslations wischte die surges-Lane leer (Overlay-Lane in allen 11 Sprachen leer, rohe CardData traegt sie 19/20) - surgesRaw cacht vor dem Wischen (??= wie traitsEn), ToRecord liest raw zuerst, Anzeigelane bit-identisch. Kanon: 6 disclosed p54-Flips (DG046 7/2->29/6: Eff 2.80->58/15 gegen 3.00, beide Baeume gemessen), 2 neue Vektoren (Surge 11/3 kreuzt 13/2-Tor; Wampa-Keyword 4->5 kreuzt 65/6), Runner Seam cards_add optional. Census: nur DG028/045/046 bewegen sich, Rest bit-identisch. Zweit-Engine tools/p108_rank_ev_verify.py rows=10 fails=0. Beweis: Harness 48237 ALL PASS (48225+12), Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.12. P109 dev.13 TOETBARKEIT UND BOESEWICHT-OPTIONEN AUF DEMSELBEN MASS (F4a-Halbzeit, T.-Ruling 02.02. "Ja, beide umstellen"): Victory.Killable und VillainOptions-Angriffswert (PickForPosition + PickLive) lesen Dice.AttackValue - dasselbe surge-/keyword-aware Mass wie die Rangschaetzung seit P108, kein Zweitrechenwerk; die sim/victory.py-Wuerfelsummen-Mirror-Familie bleibt als Geschichte ungeaendert gepinnt, Pool-Aufer ohne Kartenkontext bleiben bei der Wuerfelsumme (in einer Wuerfellane liegen nur Wuerfel, disclosed). Kanon: 12 disclosed Flips villain_options (elf nur attack_value-Account, Wahl bleibt - Reach-Klausel und Utility-Lane massunabhaengig; EIN echter Entscheidungsflip live_sorin_s4: Bombardment Value 2 sitzt 3/2 < 2 <= 41/18, Sorins gedruckte +1-Schaden-Surge-Zeile hebt den Angriff ueber die Faehigkeit - Tor-Arithmetik, pin sorin_bombardment_gate_flip). Alt-Kern gegen neue Tabellen: genau diese 12 rot, Rest gruen. Drei Gesetz-Pins law.p109_* im victory-Runner (11/3-Kreuz ueber 3er-Leiste, gesunder Statuszwilling, surgefreier Zwilling unter der Leiste). Zweit-Engine p108_rank_ev_verify.py rows=20 fails=0. Beweis: Harness 48240 ALL PASS (48237+3), Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.13. P110 dev.14 AKTIVIERUNGS-AUSGABE: ASSAULT-FIGUREN ZAEHLEN DOPPELT (T.-Frage 02.02.): gedrucktes Assault (mehrere Angriffsaktionen pro Aktivierung, unbedingt - ueber alle Sprach-Assets genau DG007/DG008/DG046/DG071, brustriemen-kodiert) zaehlt jetzt in der Aktivierungs-Rechnung: Dice.AttacksPerActivation (2/1) und Dice.ActivationAttackValue (Angriffe x AttackValue, Erwartungswert additiv pro Angriff, exakt). Aktivierungs-Verbraucher lesen die neue Stufe: WithEv/Rang-ENV, Payload-Bedrohung, Toetbarkeits-Tor, Boesewicht-Optionen; das angreifsweise Duell-Mass bleibt pro Angriff unangetastet. App-eigener Beweis: der Aktivierungsplan-Kopf verspricht Assault-Figuren langst 2 Aktionen (plan.Assault ? 2 : 1) - nur die EV-Rechnung tat so, als kaeme einer. Kanon: EIN Flip p54_both_dying_seq_canon (Offizier verliert WS-Push an das verdoppelte AT-DP-Feldmaximum 29/3, behaelt R1-Vergeltung; Gewinner und Reihenfolge identisch, Begruendung ehrlicher). Alt-Kern: genau die eine Zeile rot, Rest gruen. Zweit-Engine rows=26 (E-Web-Aktivierung 233/27 als gegengemessene Engine-Wahrheit, WS-Tor-Flip exakt beidseitig); Harness 48240 ALL PASS, Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.14. P111 dev.15 DATEN-GLEICHHEIT AT-DP-FIXTUR (T.-Go 02.02.): units_core-DG046 spaegelt jetzt die gedruckte Surge-Lane ('{B}: +1 {H}', '{B}: Pierce 2') - der AT-DP rangiert in Testvektoren mit dem Wert, den das echte Spiel ihm ueber die Bruecke laengst gibt (155/27 pro Angriff, 310/27 pro Aktivierung; zuvor 29/6/29/3 ohne Zeile). Kanon NULLE Drift, beidseitig gemessen (Lane fliesst in die Rechnung - AV springt - aber keine gepinnte Zeile hing an einem kippbaren Ergebnis). Gemeldeter Keyword-Drift war Scanner-Messfehler (Keywords der Vorkarte gegriffen), zurueckgenommen und dokumentiert. Zweit-Engine rows=30 mit zwei PARITAETS-Pins (Fixtur-Lanes programmatisch gegen die Auslieferungszeile - Drift-Klasse ist gepinnt, nicht nur repariert). Harness 48240 ALL PASS, Gates rc=0, Vollkompil APP 300/TESTS 10 rc=0, taboo 12/12; beide Stamp-Zeilen v1.0.12-dev.15.
	public static readonly string[] languageCodeList = { "En", "De", "Es", "Fr", "Pl", "It", "Hu", "No", "Ru", "Nl", "Br" };

	public static Mission mission;
	public static GameType gameType;
	public static Dictionary<string, List<MissionCard>> missionCards;
	public static Dictionary<string, string> translatedExpansionNames;//key = expansion code ie: Core
	/// <summary>
	/// all enemies (INCLUDING imports, EXCLUDING villains)
	/// </summary>
	public static List<DeploymentCard> deploymentCards;
	public static List<DeploymentCard> allyCards;
	public static List<DeploymentCard> villainCards;
	public static List<DeploymentCard> heroCards;
	/// <summary>FORM CARDS (Heart of the Empire shapeshifter forms): the
	/// DISPLAY rows of the active language (translated name/abilities box)
	/// and the ENGLISH machine rows (surges + machine fields feed the
	/// TacticalAI overlay - canonical glyphs, locale-invariant, same
	/// pattern as the help-overlay English backup). Loaded once at boot.</summary>
	public static List<FormCard> formCards = new List<FormCard>();
	public static List<FormCard> formCardsEn = new List<FormCard>();
	/// <summary>
	/// ALL enemies in the game, including imports and villains
	/// </summary>
	public static List<DeploymentCard> allEnemyDeploymentCards
	{
		get
		{
			return deploymentCards.Concat( villainCards ).ToList();
		}
	}
	//public static SessionData sessionData;
	public static SagaSession sagaSessionData;
	public static List<Expansion> ownedExpansions;
	public static List<DeploymentCard>
		deploymentHand,
		manualDeploymentList,
		deployedHeroes,//contains deployed heroes AND allies
		deployedEnemies;
	public static List<DeploymentCard> ownedFigurePacks;
	public static List<CardEvent> cardEvents;
	public static List<CardInstruction> activationInstructions;
	public static List<CardInstruction> importedActivationInstructions;
	public static List<BonusEffect> bonusEffects;
	public static List<BonusEffect> importedBonusEffects;
	public static List<DeploymentSound> deploymentSounds;
	public static Dictionary<string, List<MissionPreset>> missionPresets;
	public static ThumbnailData thumbnailData;
	//campaign data
	public static List<CampaignItem> campaignDataItems;
	public static List<CampaignReward> campaignDataRewards;

	/// <summary>
	/// all global imported characters picked up at app startup (not the Mission opt-in global imports)
	/// </summary>
	public static List<CustomToon> globalImportedCharacters;
	public static List<string> IgnoredPrefsImports
	{
		get => PlayerPrefs.GetString( "excludedImports" ).Split( '|' ).Where( x => !string.IsNullOrEmpty( x ) ).ToList();
		set
		{
			Debug.Log( $"IgnoredPrefsImports::OLD COUNT = {IgnoredPrefsImports.Count}" );
			PlayerPrefs.SetString( "excludedImports", string.Join( "|", value ) );
			Debug.Log( $"IgnoredPrefsImports::NEW COUNT = {IgnoredPrefsImports.Count}" );
		}
	}

	public static Vector3[] pipColors = new Vector3[7]
	{
		(0.3301887f).ToVector3(),
		new Vector3(0.6784314f,0,1),
		new Vector3(0,0,0),
		new Vector3(0,0.3294118f,1),
		new Vector3(0,0.735849f,0.1056484f),
		new Vector3(1,0,0),
		new Vector3(1, 202f / 255f, 40f / 255f)
	};
	public static int languageCode;
	public static UILanguage uiLanguage;
	/// <summary>
	/// Returns the 2-letter language code, ie: De
	/// </summary>
	public static string Language { get { return languageCodeList[languageCode]; } }
	/* Things affected by language
	 * UI strings
	 * events, bonus effects, instructions
	 * mission info/rules
	 * card text
	 * */

	private static List<DeploymentCard> villainsToManuallyAdd;

	//manualDeploymentList includes all owned expansion groups plus villains, minus deployment hand, plus both factions, minus reserved, minus starting, minus EARNED villains

	/// <summary>
	/// Creates all card lists, load app settings, mission presets and translations, saga mode.
	/// Called when app starts.
	/// Add Custom Characters BEFORE InitData.
	/// </summary>
	public static void InitData()
	{
		Debug.Log( "Datastore::InitData()" );

		gameType = GameType.Saga;
		string[] expansions = Enum.GetNames( typeof( Expansion ) );

		missionCards = new Dictionary<string, List<MissionCard>>();
		deploymentHand = new List<DeploymentCard>();
		manualDeploymentList = new List<DeploymentCard>();
		deployedHeroes = new List<DeploymentCard>();
		deployedEnemies = new List<DeploymentCard>();
		villainsToManuallyAdd = new List<DeploymentCard>();
		deploymentSounds = new List<DeploymentSound>();
		missionPresets = new Dictionary<string, List<MissionPreset>>();
		globalImportedCharacters = new List<CustomToon>();
		ownedFigurePacks = new List<DeploymentCard>();
		mission = null;

		cardEvents = new List<CardEvent>();
		activationInstructions = new List<CardInstruction>();
		importedActivationInstructions = new List<CardInstruction>();
		bonusEffects = new List<BonusEffect>();
		importedBonusEffects = new List<BonusEffect>();

		//load deployment sound lookup
		deploymentSounds = LoadDeploymentSounds();
		//load mission presets
		LoadMissionPresets();
		//load global imported characters saved on device
		globalImportedCharacters = FileManager.LoadGlobalImportedCharacters();
		//validate IgnoredPrefsImports, filter out groups that no longer exist on the device
		Debug.Log( $"FOUND {IgnoredPrefsImports.Count} EXCLUDED IMPORTS STORED IN PlayerPrefs" );
		var valid = globalImportedCharacters.Where( x => IgnoredPrefsImports.Contains( x.deploymentCard.customCharacterGUID.ToString() ) ).Select( x => x.deploymentCard.customCharacterGUID.ToString() ).ToList();
		if ( IgnoredPrefsImports.Count() > 0 )
			Debug.Log( $"{valid.Count()} / {IgnoredPrefsImports.Count} OF THESE EXIST ON THIS DEVICE" );
		if ( valid.Count() != IgnoredPrefsImports.Count() )
		{
			Debug.Log( $"REMOVED {IgnoredPrefsImports.Count() - valid.Count()} INVALID IMPERIALS FROM PlayerPrefs" );
		}
		IgnoredPrefsImports = valid.ToList();

		//setup language
		//default language playerprefs key should be set by now, but just in case...
		if ( PlayerPrefs.HasKey( "language" ) )
			languageCode = PlayerPrefs.GetInt( "language" );
		else
		{
			PlayerPrefs.SetInt( "language", 0 );
			PlayerPrefs.Save();
			languageCode = 0;
		}

		//cards, events, activation instructions, bonus effects, ui
		LoadTranslatedData();

		//load settings from local storage
		ownedExpansions = new List<Expansion>
		{
			//always add core
			Expansion.Core
		};
		for ( int i = 0; i < expansions.Length; i++ )
		{
			//skip core, already added by default
			if ( expansions[i] != "Core" && PlayerPrefs.HasKey( expansions[i] ) )
			{
				if ( PlayerPrefs.GetString( expansions[i] ) == "true" )
					ownedExpansions.Add( (Expansion)Enum.Parse( typeof( Expansion ), expansions[i] ) );
			}
			else
			{
				PlayerPrefs.SetString( expansions[i], "false" );
				PlayerPrefs.Save();
			}
		}
		Debug.Log( "OWNED EXPANSIONS: " + String.Join( ", ", ownedExpansions ) );
		//figure packs
		for ( int i = 62; i <= 69; i++ )
		{
			if ( PlayerPrefs.GetInt( $"figurepack{i}", 0 ) == 1 )
				ownedFigurePacks.Add( GetEnemy( $"DG0{i}" ) );
		}
	}

	public static void LoadTranslatedData()
	{
		try
		{
			string[] expansions = Enum.GetNames( typeof( Expansion ) );
			TextAsset json;
			missionCards = new Dictionary<string, List<MissionCard>>();
			//load mission card DATA
			foreach ( string expansion in expansions )
			{
				json = Resources.Load<TextAsset>( $"MissionData/{expansion}" );
				if ( json != null )
				{
					var cards = JsonConvert.DeserializeObject<List<MissionCard>>( json.text );
					missionCards.Add( expansion, cards );
				}
			}

			//load card DATA
			deploymentCards = LoadCards( "enemies" );
			allyCards = LoadCards( "allies" );
			villainCards = LoadCards( "villains" );
			heroCards = LoadCards( "heroes" );

			//events, activation instructions, bonus effects
			cardEvents = LoadEvents();
			activationInstructions = LoadInstructions();
			bonusEffects = LoadBonusEffects();
			thumbnailData = LoadThumbnailData();
			//FORM CARDS (HoteE shapeshifter forms): EN machine lane + active
			//language display lane (DataStore.formCards/formCardsEn)
			LoadFormCards();
			//ui
			uiLanguage = LoadUILanguage();
			uiLanguage.uiDeploymentGroups = LoadDeploymentCardTranslations();
			LoadMissionCardTranslations();
			//help overlays
			uiLanguage.uiHelpOverlay = LoadHelpOverlays();
			//campaign data (items, rewards)
			campaignDataItems = FileManager.LoadAssetFromResource<List<CampaignItem>>( $"Languages/{DataStore.Language}/CampaignData/items" );
			campaignDataRewards = FileManager.LoadAssetFromResource<List<CampaignReward>>( $"Languages/{DataStore.Language}/CampaignData/rewards" );

			//assign translations to card data
			SetCardTranslations( deploymentCards );
			SetCardTranslations( allyCards );
			SetCardTranslations( villainCards );
			SetCardTranslations( heroCards );

			Debug.Log( "Loaded Language: " + languageCodeList[languageCode] );
		}
		catch ( Exception e )
		{
			Utils.LogTranslationError( $"LoadTranslatedData() ERROR::Error parsing data\n{e.Message}" );
			Debug.Log( $"LoadTranslatedData() ERROR:\r\nError parsing data" );
			Debug.Log( e );
			//default to English so app loads correctly next time
			languageCode = 0;
			PlayerPrefs.SetInt( "language", 0 );
			PlayerPrefs.Save();
		}
	}

	/// <summary>
	/// new game session, called from SagaController upon NEW GAME, always called AFTER InitData
	/// </summary>
	public static void StartNewSagaSession( SagaSetupOptions opts )
	{
		sagaSessionData = new SagaSession( opts );
		gameType = GameType.Saga;
	}

	static List<DeploymentCard> LoadCards( string asset )
	{
		try
		{
			string json = Resources.Load<TextAsset>( $"CardData/{asset}" ).text;
			var obj = JsonConvert.DeserializeObject<List<DeploymentCard>>( json );
			//set default thumbnail path and outline color
			foreach ( var item in obj )
			{
				item.mugShotPath = $"CardThumbnails/Stock{item.characterType}{item.id.GetDigits()}";
				item.deploymentOutlineColor = "LightBlue";
				if ( item.isElite || item.characterType == CharacterType.Villain )
					item.deploymentOutlineColor = "Red";//default is already Blue
				if ( item.characterType == CharacterType.Ally )
					item.deploymentOutlineColor = "Green";
			}

			return obj;
		}
		catch ( JsonException e )
		{
			Utils.LogError( $"LoadCards()::Error parsing {asset}.json\n{e.Message}" );
			throw e;
		}
	}

	static List<CardEvent> LoadEvents()
	{
		try
		{
			string json = Resources.Load<TextAsset>( "Languages/" + languageCodeList[languageCode] + "/events" ).text;
			return JsonConvert.DeserializeObject<EventList>( json ).events;
		}
		catch ( JsonReaderException e )
		{
			Utils.LogTranslationError( $"LoadTranslatedData()::Error parsing Events\n{e.Message}" );
			Utils.LogError( $"LoadTranslatedData()::Error parsing Events\n{e.Message}" );
			throw e;
		}
	}

	static List<CardInstruction> LoadInstructions()
	{
		try
		{
			string json = Resources.Load<TextAsset>( "Languages/" + languageCodeList[languageCode] + "/instructions" ).text;
			return JsonConvert.DeserializeObject<List<CardInstruction>>( json );
		}
		catch ( JsonReaderException e )
		{
			Utils.LogTranslationError( $"LoadTranslatedData() ERROR:\r\nError parsing Instructions\n{e.Message}" );
			Utils.LogError( $"LoadTranslatedData() ERROR:\r\nError parsing Instructions\n{e.Message}" );
			throw e;
		}
	}

	static List<BonusEffect> LoadBonusEffects()
	{
		try
		{
			string json = Resources.Load<TextAsset>( "Languages/" + languageCodeList[languageCode] + "/bonuseffects" ).text;
			return JsonConvert.DeserializeObject<List<BonusEffect>>( json );
		}
		catch ( JsonReaderException e )
		{
			Utils.LogTranslationError( $"LoadTranslatedData() ERROR:\r\nError parsing Bonus Effects\n{e.Message}" );
			Utils.LogError( $"LoadTranslatedData() ERROR:\r\nError parsing Bonus Effects\n{e.Message}" );
			throw e;
		}
	}

	static List<DeploymentSound> LoadDeploymentSounds()
	{
		string json = Resources.Load<TextAsset>( "sounds" ).text;
		return JsonConvert.DeserializeObject<List<DeploymentSound>>( json );
	}

	static void LoadMissionPresets()
	{
		//Core, Twin, Hoth, Bespin, Jabba, Empire, Lothal, Other
		string[] e = Enum.GetNames( typeof( Expansion ) );
		for ( int i = 0; i < e.Length; i++ )
		{
			string json = Resources.Load<TextAsset>( $"MissionPresets/{e[i]}" ).text;
			missionPresets.Add( e[i].ToLower(), JsonConvert.DeserializeObject<List<MissionPreset>>( json ) );
		}
	}

	static UILanguage LoadUILanguage()
	{
		try
		{
			string englishSource = Resources.Load<TextAsset>( "Languages/En/ui" ).text;
			string translationSource = Resources.Load<TextAsset>( "Languages/" + languageCodeList[languageCode] + "/ui" ).text;

			//inject the translation, which may have omissions (which are skipped), into the English source
			//this way, SOMETHING (English) will be shown, instead of empty strings
			var englishObject = JsonConvert.DeserializeObject<UILanguage>( englishSource );
			var translationObject = JsonConvert.DeserializeObject<UILanguage>( translationSource );
			var expectedProps = typeof( UILanguage ).GetFields();

			foreach ( var prop in expectedProps )
			{
				var englishValue = prop.GetValue( englishObject );//uiTitle, etc
				var transValue = prop.GetValue( translationObject );
				try
				{
					foreach ( var field in englishValue.GetType().GetFields() )//FieldInfo
					{
						if ( field.Name == "missionTypeStrings" )
							continue;

						object value = field.GetValue( transValue );
						//check for non-null and non-empty string values
						if ( value != null
							&& !(value is string && string.IsNullOrEmpty( (string)value )) )
						{
							field.SetValue( englishValue, value );
						}
						else
							Utils.LogTranslationError( $"LoadUILanguage()::Found missing UI translation [{Language}]: {field.Name}" );
					}
				}
				catch ( Exception ) {/* Debug.Log( $"{prop.Name}, {e.Message}" );*/ }
			}

			return englishObject;
		}
		catch ( JsonReaderException e )
		{
			Utils.LogTranslationError( $"LoadTranslatedData() ERROR:\r\nError parsing UI Language\n{e.Message}" );
			Utils.LogError( $"LoadTranslatedData() ERROR:\r\nError parsing UI Language\n{e.Message}" );
			throw e;
		}
	}

	static UIDeploymentGroups LoadDeploymentCardTranslations()
	{
		string asset = "";
		try
		{
			string enemies = Resources.Load<TextAsset>( $"Languages/{languageCodeList[languageCode]}/DeploymentGroups/enemies" ).text;
			string allies = Resources.Load<TextAsset>( $"Languages/{languageCodeList[languageCode]}/DeploymentGroups/allies" ).text;
			string villains = Resources.Load<TextAsset>( $"Languages/{languageCodeList[languageCode]}/DeploymentGroups/villains" ).text;
			string heroes = Resources.Load<TextAsset>( $"Languages/{languageCodeList[languageCode]}/DeploymentGroups/heroes" ).text;

			asset = "enemies";
			List<CardLanguage> enemyCards = JsonConvert.DeserializeObject<List<CardLanguage>>( enemies );
			asset = "allies";
			List<CardLanguage> allyCards = JsonConvert.DeserializeObject<List<CardLanguage>>( allies );
			asset = "villains";
			List<CardLanguage> villainCards = JsonConvert.DeserializeObject<List<CardLanguage>>( villains );
			asset = "heroes";
			List<CardLanguage> heroCards = JsonConvert.DeserializeObject<List<CardLanguage>>( heroes );

			return new UIDeploymentGroups() { allyCards = allyCards, villainCards = villainCards, heroCards = heroCards, enemyCards = enemyCards };
		}
		catch ( JsonReaderException e )
		{
			Utils.LogTranslationError( $"LoadCardTranslations({asset})::Error parsing Card Languages\n{e.Message}" );
			Utils.LogError( $"LoadCardTranslations({asset})::Error parsing Card Languages\n{e.Message}" );
			throw e;
		}
	}

	/// <summary>
	/// loads translations for ALL expansions
	/// </summary>
	static void LoadMissionCardTranslations()
	{
		string asset = "";
		translatedExpansionNames = new Dictionary<string, string>();
		try
		{
			for ( int i = 0; i < Enum.GetNames( typeof( Expansion ) ).Length; i++ )
			{
				asset = ((Expansion)i).ToString();
				string missions = Resources.Load<TextAsset>( $"Languages/{languageCodeList[languageCode]}/MissionCardText/{(Expansion)i}" ).text;
				var cards = JsonConvert.DeserializeObject<List<MissionCard>>( missions );
				//set translation data ONLY
				for ( int e = 0; e < cards.Count; e++ )
				{
					missionCards[((Expansion)i).ToString()][e].expansion = (Expansion)i;
					missionCards[((Expansion)i).ToString()][e].name = cards[e].name;
					missionCards[((Expansion)i).ToString()][e].descriptionText = cards[e].descriptionText;
					missionCards[((Expansion)i).ToString()][e].bonusText = cards[e].bonusText;
					missionCards[((Expansion)i).ToString()][e].heroText = cards[e].heroText;
					missionCards[((Expansion)i).ToString()][e].allyText = cards[e].allyText;
					missionCards[((Expansion)i).ToString()][e].villainText = cards[e].villainText;
					missionCards[((Expansion)i).ToString()][e].tagsText = cards[e].tagsText;
					missionCards[((Expansion)i).ToString()][e].expansionText = cards[e].expansionText;
					missionCards[((Expansion)i).ToString()][e].rebelRewardText = cards[e].rebelRewardText;
					missionCards[((Expansion)i).ToString()][e].imperialRewardText = cards[e].imperialRewardText;
				}

				if ( ((Expansion)i) != Expansion.Other )
					translatedExpansionNames.Add( ((Expansion)i).ToString(), missionCards[((Expansion)i).ToString()][0].expansionText );
				else
					translatedExpansionNames.Add( "Other", uiLanguage.uiCampaign.otherUC );
			}
		}
		catch ( JsonReaderException e )
		{
			Utils.LogTranslationError( $"LoadMissionCardTranslations({asset})::Error parsing Card Languages\n{e.Message}" );
			Utils.LogError( $"LoadMissionCardTranslations({asset})::Error parsing Card Languages\n{e.Message}" );
			throw e;
		}
	}

	public static void SetCardTranslations( List<DeploymentCard> toCards )
	{
		try
		{
			var langCards = uiLanguage.uiDeploymentGroups.enemyCards;
			langCards = langCards.Concat( uiLanguage.uiDeploymentGroups.heroCards ).ToList();
			langCards = langCards.Concat( uiLanguage.uiDeploymentGroups.villainCards ).ToList();
			langCards = langCards.Concat( uiLanguage.uiDeploymentGroups.allyCards ).ToList();

			for ( int i = 0; i < toCards.Count; i++ )
			{
				//don't try to load card data TO a dummy hero, since no data exists
				if ( !toCards[i].isDummy )
				{
					var langcard = langCards.Where( x => x.id == toCards[i].id ).FirstOr( null );
					//sanity check, will fail for imported characters (normal behavior when loading state)
					if ( langcard != null )
					{
						//Player-25 M14b-C1: cache the ENGLISH trait lane on the
						//FIRST pass, before the localized overwrite erases it
						//(??= keeps the first capture; later passes - state
						//restore re-runs this - must not re-cache the localized
						//lane as EN). Imported cards (langcard==null branch)
						//never get a cache -> consumers keep the old comparison.
						toCards[i].traitsEn = toCards[i].traitsEn ?? toCards[i].traits;
						// P108 F4a: same cache law for the printed surges
						// lane - the language overlays carry surges EMPTY,
						// so without this capture the surge-aware ranking
						// yardstick (Dice.AttackValue) never sees a surge
						// line in the live game. ??= semantics: the FIRST
						// pass captures the raw EN lane; restore re-runs
						// must not re-cache the localized (empty) lane.
						toCards[i].surgesRaw = toCards[i].surgesRaw ?? toCards[i].surges;
						toCards[i].name = langcard.name;
						toCards[i].subname = langcard.subname;
						toCards[i].ignored = langcard.ignored;
						toCards[i].traits = langcard.traits;
						toCards[i].surges = langcard.surges;
						toCards[i].keywords = langcard.keywords;
						toCards[i].abilities = langcard.abilities;
					}
					else
					{
						Utils.LogTranslationError( $"SetCardTranslations()::langcard is null::{toCards[i].name}/{toCards[i].id}" );
						Debug.Log( $"SetCardTranslations()::langcard is null::{toCards[i].name}/{toCards[i].id}" );
						//Utils.LogError( $"SetCardTranslations()::langcard is null::{toCards[i].name}/{toCards[i].id}" );
					}
				}
			}
		}
		catch ( Exception e )
		{
			Utils.LogError( $"SetCardTranslations()::Error parsing card data\n{e.Message}" );
		}
	}

	/// <summary>
	/// FORM CARDS (HoteE shapeshifter forms). The ENGLISH file is the
	/// MACHINE lane and loads ALWAYS: the TacticalAI overlay and the save
	/// ids read canonical surges + machine fields from it (locale-invariant
	/// by FormCardsGate law, same EN-backup pattern as the help overlays).
	/// The active-language file is the DISPLAY lane (translated form name,
	/// abilities box and accuracy line); missing/broken translation falls
	/// back to the EN rows. Boot line "LoadFormCards()::" is the pin.
	/// </summary>
	static void LoadFormCards()
	{
		formCardsEn = new List<FormCard>();
		try
		{
			string backup = Resources.Load<TextAsset>( "Languages/En/form_cards" ).text;
			formCardsEn = JsonConvert.DeserializeObject<List<FormCard>>( backup ) ?? new List<FormCard>();
		}
		catch ( Exception e )
		{
			Utils.LogTranslationError( $"LoadFormCards()::Error parsing EN form_cards.json\n{e.Message}" );
		}
		formCards = formCardsEn;
		try
		{
			string txt = Resources.Load<TextAsset>( $"Languages/{languageCodeList[languageCode]}/form_cards" ).text;
			var list = JsonConvert.DeserializeObject<List<FormCard>>( txt );
			if ( list != null && list.Count > 0 ) formCards = list;
		}
		catch ( Exception e )
		{
			Utils.LogTranslationError( $"LoadFormCards()::Error parsing form_cards.json for language, using EN\n{e.Message}" );
		}
		Debug.Log( $"LoadFormCards()::{formCards.Count} form rows ({languageCodeList[languageCode]}), machine rows {formCardsEn.Count}" );
	}

	/// <summary>The form family of a deployment card id, display lane,
	/// printed box order. The printed correspondence law (a form card may
	/// only go onto the card of its subname) is the machine matchesIds
	/// belt - session card names carry the LANGUAGE name (OVERWRITE law).</summary>
	public static List<FormCard> FormCardsFor( string cardId )
	{
		var outl = new List<FormCard>();
		if ( string.IsNullOrEmpty( cardId ) || formCards == null ) return outl;
		foreach ( var f in formCards )
			if ( f != null && f.matchesIds != null && Array.IndexOf( f.matchesIds, cardId ) >= 0 )
				outl.Add( f );
		outl.Sort( ( a, b ) => a.order.CompareTo( b.order ) );
		return outl;
	}

	/// <summary>EN machine row of a form id (AI overlay lane + id check).</summary>
	public static FormCard FormRowEn( string formId )
	{
		if ( string.IsNullOrEmpty( formId ) || formCardsEn == null ) return null;
		foreach ( var f in formCardsEn ) if ( f != null && f.id == formId ) return f;
		return null;
	}

	/// <summary>Active-language display row of a form id.</summary>
	public static FormCard FormRow( string formId )
	{
		if ( string.IsNullOrEmpty( formId ) || formCards == null ) return null;
		foreach ( var f in formCards ) if ( f != null && f.id == formId ) return f;
		return null;
	}

	/// <summary>The form a deployed group currently holds (display row);
	/// an unknown stored id (renamed data asset) degrades to null = the
	/// printed base card, never a crash.</summary>
	public static FormCard ActiveFormOf( DeploymentCard cd ) =>
		cd == null || string.IsNullOrEmpty( cd.activeFormCardId ) ? null : FormRow( cd.activeFormCardId );

	/// <summary>UNIQUEITY law (Consolidated Rules, Form Cards): only one
	/// copy of each form may be in play. Ids currently held by any OTHER
	/// living deployed group - the prompt offers only what is available.</summary>
	public static HashSet<string> FormsHeldByOthers( DeploymentCard except )
	{
		var held = new HashSet<string>();
		if ( deployedEnemies == null ) return held;
		foreach ( var cd in deployedEnemies )
			if ( cd != null && !ReferenceEquals( cd, except ) && !cd.isDummy && cd.currentSize > 0
			     && !string.IsNullOrEmpty( cd.activeFormCardId ) )
				held.Add( cd.activeFormCardId );
		return held;
	}

	static UIHelpOverlay LoadHelpOverlays()
	{
		try
		{
			//load the English backup
			string backupOverlay = Resources.Load<TextAsset>( $"Languages/EN/help" ).text;
			List<HelpOverlayPanel> backupList = JsonConvert.DeserializeObject<List<HelpOverlayPanel>>( backupOverlay );
			Debug.Log( $"Loaded English backup UI Help Overlay panels" );
			uiLanguage.uiHelpOverlayBackup = new UIHelpOverlay() { helpOverlayPanels = backupList.ToArray() };

			//try to load the translated version
			string helpOverlay = Resources.Load<TextAsset>( $"Languages/{languageCodeList[languageCode]}/help" ).text;
			List<HelpOverlayPanel> list = JsonConvert.DeserializeObject<List<HelpOverlayPanel>>( helpOverlay );
			Debug.Log( $"Found Help Overlays for {list.Count} Panels" );
			return new UIHelpOverlay() { helpOverlayPanels = list.ToArray() };
		}
		catch ( JsonException e )
		{
			Utils.LogTranslationError( $"LoadHelpOverlays()::Error parsing help.json\n{e.Message}" );
			Utils.LogError( $"LoadHelpOverlays()::Error parsing help.json\n{e.Message}" );
			throw e;
		}
		catch ( Exception e )
		{
			Utils.LogTranslationError( $"LoadHelpOverlays()::Error loading help.json\n{e.Message}" );
			Utils.LogError( $"LoadHelpOverlays()::Error loading help.json\n{e.Message}" );
			return uiLanguage.uiHelpOverlayBackup;//fallback to English if translation is missing or broken
		}
	}

	public static ThumbnailData LoadThumbnailData()
	{
		try
		{
			string json = Resources.Load<TextAsset>( "CardData/thumbnails" ).text;
			return JsonConvert.DeserializeObject<ThumbnailData>( json );
		}
		catch ( JsonReaderException e )
		{
			Utils.LogError( $"LoadTranslatedData()::Error parsing Bonus Effects\n{e.Message}" );
			throw e;
		}
	}

	public static void AddExpansion( string exp )
	{
		PlayerPrefs.SetString( exp, "true" );
		PlayerPrefs.Save();
		Expansion xp = (Expansion)Enum.Parse( typeof( Expansion ), exp );
		if ( !ownedExpansions.Contains( xp ) )
			ownedExpansions.Add( xp );
	}

	public static void RemoveExpansions( string exp )
	{
		PlayerPrefs.SetString( exp, "false" );
		PlayerPrefs.Save();
		Expansion xp = (Expansion)Enum.Parse( typeof( Expansion ), exp );
		if ( ownedExpansions.Contains( xp ) )
			ownedExpansions.Remove( xp );
	}

	/// <summary>
	/// When a Mission starts, adds Mission-embedded custom characters and associated data
	/// </summary>
	public static void AddEmbeddedImportsToPools( bool skipCard = false )
	{
		if ( mission != null )
		{
			foreach ( var item in mission.customCharacters )
			{
				if ( !skipCard )
				{
					Debug.Log( $"AddEmbeddedImportsToPools()::Adding embedded card: {item.cardName}::{item.cardID}" );
					//add non-villains
					if ( item.deploymentCard.characterType == CharacterType.Imperial )
					{
						item.deploymentCard.customCharacterGUID = item.customCharacterGUID;
						deploymentCards.Add( item.deploymentCard );
					}
					//add villains
					else if ( item.deploymentCard.characterType == CharacterType.Villain )
					{
						item.deploymentCard.customCharacterGUID = item.customCharacterGUID;
						villainCards.Add( item.deploymentCard );
					}
					//add allies and rebels
					else if ( item.deploymentCard.characterType == CharacterType.Ally || item.deploymentCard.characterType == CharacterType.Rebel )
					{
						item.deploymentCard.customCharacterGUID = item.customCharacterGUID;
						allyCards.Add( item.deploymentCard );
					}
					else if ( item.deploymentCard.characterType == CharacterType.Hero )
					{
						item.deploymentCard.customCharacterGUID = item.customCharacterGUID;
						heroCards.Add( item.deploymentCard );
					}
				}

				Debug.Log( $"AddEmbeddedImportsToPools()::Adding instructions/effects for {item.cardName}/{item.cardID}" );
				//activation instructions
				importedActivationInstructions.Add( item.cardInstruction );
				//bonus effects
				importedBonusEffects.Add( item.bonusEffect );
			}
		}
		else
			Debug.Log( "AddEmbeddedImportsToPools()::Mission is NULL, skipping" );
	}

	/// <summary>
	/// When a Mission starts, adds globally imported characters and associated data from current sesssion, skipCard upon restoring state
	/// </summary>
	public static void AddGlobalImportsToPools( bool skipCard = false )
	{
		//when restoring the game, skip adding card to pool since pool state is already restored (skipCard)
		//instructions and bonus effects for global imports are already added to their respective pools when the toons are imported (FileManager)
		foreach ( var item in sagaSessionData.globalImportedCharacters )
		{
			if ( !skipCard )
			{
				//only need to add Imperials because heroes/allies/villains are already added to their own special Lists
				//rebel types aren't needed because they aren't used as GLOBAL imports, only EMBEDDED inside Missions
				if ( item.characterType == CharacterType.Imperial )
				{
					Debug.Log( $"AddGlobalImportsToPools()::Adding embedded card: {item.name}::{item.customCharacterGUID}" );
					//item.deploymentCard.customCharacterGUID = item.customCharacterGUID;
					deploymentCards.Add( item );
				}
			}
		}
	}

	public static void CreateManualDeployment()
	{
		Debug.Log( "CreateManualDeployment()" );
		//filter owned expansions
		var available = deploymentCards
			.OwnedPlusOther()
			.ToList();
		//add all villains
		available = available.Concat( villainCards ).ToList();
		//filter out reserved/starting/earned villains
		available = available
			.MinusInDeploymentHand()
			.MinusReserved()
			.MinusStarting()
			.MinusEarnedVillains();

		//add any earned villains that didn't make it into the dep hand
		available.AddRange( villainsToManuallyAdd );
		//foreach ( var cd in villainsToManuallyAdd )
		//{
		//	Debug.Log( "TO ADD: " + cd.name );
		//}

		available.Sort( ( x, y ) =>
		 {
			 if ( double.Parse( x.id.GetDigits() ) == double.Parse( y.id.GetDigits() ) )
				 return 0;
			 else
				 return double.Parse( x.id.GetDigits() ) < double.Parse( y.id.GetDigits() ) ? -1 : 1;
		 } );

		manualDeploymentList = available.ToList();
		Debug.Log( $"MANUAL GROUP SIZE: {manualDeploymentList.Count} CARDS" );
	}

	public static void SortManualDeployList()
	{
		manualDeploymentList.Sort( ( x, y ) =>
		{
			if ( double.Parse( x.id.GetDigits() ) == double.Parse( y.id.GetDigits() ) )
				return 0;
			else
				return double.Parse( x.id.GetDigits() ) < double.Parse( y.id.GetDigits() ) ? -1 : 1;
		} );
	}

	public static void CreateDeploymentHand( List<DeploymentCard> EarnedVillains, int threatLevel )
	{
		var available = deploymentCards
			.OwnedPlusOther()
			.FilterByFaction()
			.MinusIgnored()
			.MinusStarting()
			.MinusReserved()
			.ToList();
		//Debug.Log( $"OF {deploymentCards.cards.Count} CARDS, USING {available.Count()}" );

		//add earned villains that are NOT reserved
		available = available.Concat( EarnedVillains.MinusReserved() ).ToList();
		//Debug.Log( $"ADD VILLAINS FILTERED TO {available.Count()} CARDS" );

		//filter available list by threat level and tier
		if ( threatLevel <= 3 )
			available = GetCardsByTier( available.ToList(), 2, 2, 0 );
		else if ( threatLevel == 4 )
			available = GetCardsByTier( available.ToList(), 1, 2, 1 );
		else if ( threatLevel >= 5 )
			available = GetCardsByTier( available.ToList(), 1, 2, 2 );

		//if there are any non-reserved earned villains and none were added to Hand above, "help" add one (50% chance)
		if ( EarnedVillains.MinusReserved().Count > 0
			&& !available.Any( x => EarnedVillains.MinusReserved().ContainsCard( x ) )
			&& GlowEngine.RandomBool() )
		{
			int[] rv = GlowEngine.GenerateRandomNumbers( EarnedVillains.Count );
			var v = EarnedVillains[rv[0]];
			available = available.Concat( new List<DeploymentCard>() { v } ).ToList();
			//add any remaining non-reserved earned villains back into manual deploy list
			foreach ( var cd in EarnedVillains.MinusReserved() )
			{
				if ( !available.ContainsCard( cd ) )
					villainsToManuallyAdd.Add( cd );
			}
			//Debug.Log( $"ADDED A VILLAIN (50%): {v.name}" );
		}
		else
		{
			//if no non-reserved earned villain was added to Hand or by 50% chance above, add it to manual deployment list
			foreach ( var cd in EarnedVillains.MinusReserved() )
			{
				if ( !available.ContainsCard( cd ) )
				{
					//Debug.Log( "VILLAIN *NOT* ADDED TO DH: " + cd.name );
					villainsToManuallyAdd.Add( cd );
				}
			}
		}

		Debug.Log( $"DEPLOYMENT HAND SIZE: {available.Count()} CARDS" );
		for ( int i = 0; i < available.Count(); i++ )
		{
			Debug.Log( $"DEPLOYMENT HAND::{available.ElementAt( i ).name}::{available.ElementAt( i ).id}" );
		}
		//finally, create the Hand from the filtered list
		deploymentHand = available.ToList();
	}

	/// <summary>
	/// Classic mode
	/// </summary>
	public static bool LoadState()
	{
		string json = "";
		try
		{
			//deployment hand
			string path = Path.Combine( FileManager.classicSessionPath, "deploymenthand.json" );
			using ( StreamReader sr = new StreamReader( path ) )
			{
				json = sr.ReadToEnd();
			}
			deploymentHand = JsonConvert.DeserializeObject<List<DeploymentCard>>( json );

			//manual deployment deck
			path = Path.Combine( FileManager.classicSessionPath, "manualdeployment.json" );
			using ( StreamReader sr = new StreamReader( path ) )
			{
				json = sr.ReadToEnd();
			}
			manualDeploymentList = JsonConvert.DeserializeObject<List<DeploymentCard>>( json );

			//deployed enemies
			path = Path.Combine( FileManager.classicSessionPath, "deployedenemies.json" );
			using ( StreamReader sr = new StreamReader( path ) )
			{
				json = sr.ReadToEnd();
			}
			deployedEnemies = JsonConvert.DeserializeObject<List<DeploymentCard>>( json );

			//deployed heroes
			path = Path.Combine( FileManager.classicSessionPath, "heroesallies.json" );
			using ( StreamReader sr = new StreamReader( path ) )
			{
				json = sr.ReadToEnd();
			}
			deployedHeroes = JsonConvert.DeserializeObject<List<DeploymentCard>>( json );

			//remaining events
			path = Path.Combine( FileManager.classicSessionPath, "events.json" );
			using ( StreamReader sr = new StreamReader( path ) )
			{
				json = sr.ReadToEnd();
			}
			cardEvents = JsonConvert.DeserializeObject<List<CardEvent>>( json );

			//set card text translations
			SetCardTranslations( deploymentHand );
			SetCardTranslations( manualDeploymentList );
			SetCardTranslations( deployedEnemies );
			SetCardTranslations( deployedHeroes );
			cardEvents = (from ev in LoadEvents() join ev2 in cardEvents on ev.eventID equals ev2.eventID select ev).ToList();

			return true;
		}
		catch ( Exception e )
		{
			Utils.LogError( "LoadState()::" + e.Message );
			return false;
		}
	}

	/// <summary>
	/// Randomly gets the requested number of cards according to tier
	/// </summary>
	static List<DeploymentCard> GetCardsByTier( List<DeploymentCard> haystack, int t1, int t2, int t3 )
	{
		List<DeploymentCard> retval = new List<DeploymentCard>();
		;
		if ( t1 > 0 )
		{
			var g = haystack.Where( x => x.tier == 1 ).ToList();
			int[] rands = GlowEngine.GenerateRandomNumbers( g.Count() );
			for ( int i = 0; i < Math.Min( g.Count(), t1 ); i++ )
				retval.Add( g[rands[i]] );
		}
		if ( t2 > 0 )
		{
			var g = haystack.Where( x => x.tier == 2 ).ToList();
			int[] rands = GlowEngine.GenerateRandomNumbers( g.Count() );
			for ( int i = 0; i < Math.Min( g.Count(), t2 ); i++ )
				retval.Add( g[rands[i]] );
		}
		if ( t3 > 0 )
		{
			var g = haystack.Where( x => x.tier == 3 ).ToList();
			int[] rands = GlowEngine.GenerateRandomNumbers( g.Count() );
			for ( int i = 0; i < Math.Min( g.Count(), t3 ); i++ )
				retval.Add( g[rands[i]] );
		}

		return retval;
	}

	/// <summary>
	/// Includes globally imported heroes at app startup
	/// </summary>
	public static DeploymentCard GetHero( string id )
	{
		return heroCards.Concat( globalImportedCharacters.Where( x => x.deploymentCard.characterType == CharacterType.Hero ).Select( x => x.deploymentCard ) ).FirstOrDefault( x => x.id == id ) ?? null;
	}

	/// <summary>
	/// Includes globally imported heroes (not opt-in)
	/// </summary>
	//public static DeploymentCard GetAlly( string id )
	//{
	//	return allyCards.Concat( globalImportedCharacters.Where( x => x.deploymentCard.characterType == CharacterType.Ally ).Select( x => x.deploymentCard ) ).First( x => x.id == id ) ?? null;
	//}

	/// <summary>
	/// Get a normal or villain from the id
	/// </summary>
	public static DeploymentCard GetEnemy( string id )
	{
		//also search hero and villain global imports
		var imports = globalImportedCharacters.Where( x => x.deploymentCard.characterType == CharacterType.Imperial || x.deploymentCard.characterType == CharacterType.Villain ).Select( x => x.deploymentCard );

		if ( villainCards.Concat( imports ).Any( x => x.id == id ) )
			return villainCards.Where( x => x.id == id ).FirstOr( null );
		else if ( deploymentCards.Concat( imports ).Any( x => x.id == id ) )
			return deploymentCards.Concat( imports ).Where( x => x.id == id ).FirstOr( null );
		else
			return null;
	}

	/// <summary>
	/// CAN be in dep hand, minus deployed, minus reserved, minus ignored
	/// </summary>
	public static DeploymentCard GetNonEliteVersion( DeploymentCard elite )
	{
		//starting groups already deployed, no need to filter
		//1) filter to NON elites only
		//2) the elite version of the card (passed into this method) will have the NON elite NAME in its name property
		var valid = deploymentCards
			.Where( x => !x.isElite )
			.Where( x => elite.name.ToLowerInvariant().Contains( x.name.ToLowerInvariant() ) ).ToList()
			.MinusDeployed()
			.MinusReserved()
			.MinusIgnored();
		return valid.FirstOr( null );
	}

	/// <summary>
	/// CAN be in dep hand, minus deployed, minus reserved, minus ignored
	/// </summary>
	public static DeploymentCard GetEliteVersion( DeploymentCard cd )
	{
		//starting groups already deployed, no need to filter
		//1) filter to elites only
		//2) the elite version of the card will have the NAME in its name property
		var valid = deploymentCards
			.Where( x => x.isElite )
			.Where( x => x.name.ToLowerInvariant().Contains( cd.name.ToLowerInvariant() ) ).ToList()
			.MinusDeployed()
			.MinusReserved()
			.MinusIgnored();
		return valid.FirstOr( null );
	}

	/// <summary>
	/// Calculate and return a valid reinforcement, optionally applying a -1 rcost modifier for Onslaught, if Saga game also checks override if it CAN reinforce
	/// </summary>
	public static DeploymentCard GetReinforcement( int currentThreat, bool isOnslaught = false )
	{
		//up to 2 groups reinforce, this method handles ONE
		//get deployed groups that CAN reinforce
		//	-reinforce cost > 0
		//	- current size < max size
		//	-reinforce cost <= current threat
		int costModifier = 0;
		if ( isOnslaught )
			costModifier = 1;

		var valid = deployedEnemies.Where( x =>
			x.rcost >= 0 &&
			x.currentSize < x.size &&
			Math.Max( 1, x.rcost - costModifier ) <= currentThreat ).ToList();

		if ( gameType == GameType.Saga )
		{
			//check for "canReinforce" override and remove those cards if they can't
			for ( int i = valid.Count - 1; i >= 0; i-- )
			{
				var ovrd = sagaSessionData.gameVars.GetDeploymentOverride( valid[i].id );
				if ( ovrd != null && !ovrd.canReinforce )
				{
					Debug.Log( "GetReinforcement()::SKIPPING CANNOT REINFORCE::" + ovrd.ID + "::" + ovrd.nameOverride );
					valid.RemoveAt( i );
				}
			}
		}

		if ( valid.Count > 0 )
		{
			// TAC M14d-R (T. 06.11, CONCEPT_reinforce.md): which wounded
			// group gets the returning figure is a TACTICAL decision - the
			// bridge ranks the legal candidates deterministically (anchor
			// proximity, then printed strength). Tactical mode off, single
			// candidate or any bridge error => the legacy RNG line below runs
			// VERBATIM (OFF restores bit-identical legacy).
			if ( TacticalAI.TacticalAIBridge.TryChooseReinforcement( valid, out var tactical ) )
				return tactical;
			int[] rnd = GlowEngine.GenerateRandomNumbers( valid.Count );
			//Debug.Log( "GET: " + valid[rnd[0]].currentSize );
			return valid[rnd[0]];
		}

		return null;
	}

	/// <summary>
	/// Calculate and return a deployable group from the hand, DOES NOT remove
	/// it from the deployment hand.
	/// MODE GATE (T. 06.11, standing rule: our changes may only touch the
	/// Tactical AI - Legacy must stay exactly as it was when the mode is off):
	/// Tactical AI active on this mission => the strict deterministic economy
	/// (GetStrictDeployable). Mode off => the legacy "fuzzy deployment" below
	/// runs VERBATIM - tier-3 cost+3 overrun and the ELITE DEPLOYMENT COIN
	/// FLIP included, same RNG stream as the GlowPuff-era app.
	/// Same pattern as GetReinforcement/TryChooseReinforcement (M14d-R).
	/// </summary>
	public static DeploymentCard GetFuzzyDeployable( int currentThreat, bool isOnslaught = false )
	{
		if ( TacticalAI.TacticalAIBridge.TacticalMissionActive() )
			return GetStrictDeployable( currentThreat, isOnslaught );

		/*
		 If the app chooses to deploy a Tier III (=expensive) group, but does not have enough threat by up to 3 points, it still deploys the unit and reduces threat to 0. This way, the deployment of expensive units does not hinge on a tiny amount of missing threat, but doesn't simply make them cheaper. Example: The app chooses to deploy an AT-ST (threat cost 14). It can deploy even if there is only 11, 12, or 13 threat left
		*/

		List<DeploymentCard> tier1Group = new List<DeploymentCard>();
		List<DeploymentCard> tier2Group = new List<DeploymentCard>();
		DeploymentCard tier3Group = null;
		List<DeploymentCard> tier23Group = new List<DeploymentCard>();
		DeploymentCard validEnemy = null;
		int[] rnd;
		int t2modifier = 0;
		int t3modifier = 0;
		if ( isOnslaught )
		{
			t2modifier = 1;
			t3modifier = 2;
		}

		//get tier 1 affordable groups
		if ( deploymentHand.Any( x =>
			x.tier == 1 &&
			x.cost <= currentThreat ) )
		{
			tier1Group = deploymentHand.Where( x => x.tier == 1 && x.cost <= currentThreat ).ToList();
		}

		//get tier 2 affordable groups
		if ( deploymentHand.Any( x =>
			x.tier == 2 &&
			x.cost - t2modifier <= currentThreat ) )
		{
			tier2Group = deploymentHand.Where( x =>
			x.tier == 2 &&
			x.cost - t2modifier <= currentThreat )
			.ToList();
		}

		//concatenate the tier 1 and tier 2 groups
		tier23Group = tier1Group.Concat( tier2Group ).ToList();
		//filter list - minus deployed
		tier23Group = tier23Group.MinusDeployed();
		//now get ONE of them randomly IF there are any
		if ( tier23Group.Count > 0 )
		{
			rnd = GlowEngine.GenerateRandomNumbers( tier23Group.Count );
			validEnemy = tier23Group[rnd[0]];
		}

		//get a random tier 3 group from deployment hand with cost up to 3 over current threat and NOT DEPLOYED, if one exists
		if ( deploymentHand.Any( x =>
				x.tier == 3 &&
				x.cost - t3modifier <= currentThreat + 3 &&
				!deployedEnemies.ContainsCard( x )
		) )
		{
			var t3 = deploymentHand.Where( x =>
				x.tier == 3 &&
				x.cost - t3modifier <= currentThreat + 3 &&
				!deployedEnemies.ContainsCard( x )
			).ToList();

			if ( t3.Count > 0 )
			{
				rnd = GlowEngine.GenerateRandomNumbers( t3.Count );
				tier3Group = t3[rnd[0]];
			}
		}

		//if there are valid tier 3 AND tier 1/2 groups, there is a 50/50 chance of either being returned
		if ( validEnemy != null && tier3Group != null )
		{
			Debug.Log( "ELITE DEPLOYMENT COIN FLIP" );
			if ( GlowEngine.RandomBool() )
			{
				return validEnemy;
			}
			else
			{
				return tier3Group;
			}
		}
		//otherwise try to return the tier 3 group, if any picked
		else if ( validEnemy == null && tier3Group != null )
			return tier3Group;

		//finally try to return the tier1/2 group, even if it's null
		return validEnemy;
	}

	/// <summary>
	/// TAC threat-economy law (T. 06.11): wir cheaten nicht - gekauft wird
	/// exakt das, wofür die Bedrohung reicht, und dann aber alles davon.
	/// Runs ONLY while the Tactical AI is active on this mission (see the mode
	/// gate in GetFuzzyDeployable); Legacy keeps its fuzzy deployment untouched.
	/// The strict law drops the two legacy app emulations:
	///  (a) the tier-3 cost+3 OVERRUN buys elites with threat that does not
	///     exist (the deduct then clamps the bill to zero - free power),
	///  (b) the "ELITE DEPLOYMENT COIN FLIP" lets hidden RNG decide elite vs.
	///     regular whenever both are affordable.
	/// Neither belongs in the deterministic economy. The coin flip was never a
	/// persona bonus: it is original clean-room app code predating TAC-AI;
	/// personas ride the separate, public CostFor discount and the elite_swap
	/// channel only (Delta-0 untouched).
	/// Law, fully deterministic:
	/// * candidates: deploymentHand minus deployed (same MinusDeployed law),
	/// * affordable: DeployCost(card, isOnslaught) <= currentThreat - persona
	///   discount FIRST, then the public onslaught reductions (tier2 -1,
	///   tier3 -2), floored at 0, NO overrun,
	/// * pick: highest DeployCost first - the threat must not rot while
	///   something affordable is in hand; ties break on tier, name and id
	///   Ordinal (no RNG, stable across reloads).
	/// </summary>
	static DeploymentCard GetStrictDeployable( int currentThreat, bool isOnslaught )
	{
		var candidates = deploymentHand.MinusDeployed()
			.Where( x => DeployCost( x, isOnslaught ) <= currentThreat )
			// P41e USEFULNESS buy gate (card t_1f93d98d; spec 4-D3-C/C2,
			// 9.3-4): a Massive asks USEFUL-DP != {} (D6 override => USEFUL
			// by definition; fail-open on unknown facts). The gate is one
			// call into the bridge's ONE law (MassiveBuyUseful) - it only
			// removes dead candidates BEFORE the OrderBy below, so the
			// strongest USEFUL alternative at the same threat wins the slot
			// (skip + rerank; no cost is re-priced, the printed bill law
			// stays untouched). This function is tactical-only by
			// construction (GetFuzzyDeployable's mode gate); the legacy
			// fuzzy branch above stays VERBATIM for mode-off.
			.Where( x => TacticalAI.TacticalAIBridge.MassiveBuyUseful( x ) )
			.ToList();
		if ( candidates.Count == 0 )
			return null;

		var best = candidates
			.OrderByDescending( x => DeployCost( x, isOnslaught ) )
			.ThenBy( x => x.tier )
			.ThenBy( x => x.name ?? "", StringComparer.Ordinal )
			.ThenBy( x => x.id ?? "", StringComparer.Ordinal )
			.First();
		Debug.Log( "GetFuzzyDeployable()::" + best.name + "::cost=" + DeployCost( best, isOnslaught )
			+ "::threat=" + currentThreat + " [deterministic, strict budget, no RNG]" );
		return best;
	}

	/// <summary>
	/// Single truth for deployable purchases (T. 06.11): the affordability
	/// check AND every ModifyThreat deduction call THIS - they can never
	/// diverge again. Persona discount on the printed cost first (public
	/// value, see PersonaState.CostFor), then the printed onslaught
	/// reductions (tier1 unchanged, tier2 -1, tier3 -2), floored at 0.
	/// </summary>
	public static int DeployCost( DeploymentCard card, bool isOnslaught )
	{
		int cost = Mathf.Max( 0, TacticalAI.PersonaState.CostFor( card, card.cost ) );
		if ( isOnslaught && card.tier == 2 )
			cost = Mathf.Max( 0, cost - 1 );
		else if ( isOnslaught && card.tier == 3 )
			cost = Mathf.Max( 0, cost - 2 );
		return cost;
	}

	/// <summary>
	/// 'id' is case insensitive and can optionally contain a space between the expansion and #, such as 'core 1'
	/// </summary>
	public static MissionCard GetMissionCard( string id )
	{
		if ( id != null && id != "Custom" )
		{
			foreach ( var item in missionCards.Keys )
			{
				foreach ( var card in missionCards[item] )
				{
					if ( card.id.ToLower() == id.ToLower().Replace( " ", "" ) )
						return card;
				}
			}
		}

		return null;
	}

	public static CardInstruction GetActivationInstruction( string id )
	{
		var list = activationInstructions.Concat( importedActivationInstructions );
		return list.Where( x => x.instID.ToLower() == id.ToLower() ).FirstOr( null );
	}

	public static BonusEffect GetBonusEffect( string id )
	{
		var list = bonusEffects.Concat( importedBonusEffects );
		return list.Where( x => x.bonusID.ToLower() == id.ToLower() ).FirstOr( null );
	}

	public static void SetDefaultPlayerPrefs()
	{
		if ( !PlayerPrefs.HasKey( "music" ) )
			PlayerPrefs.SetInt( "music", 1 );
		if ( !PlayerPrefs.HasKey( "sound" ) )
			PlayerPrefs.SetInt( "sound", 1 );
		if ( !PlayerPrefs.HasKey( "bloom2" ) )
			PlayerPrefs.SetInt( "bloom2", 0 );
		if ( !PlayerPrefs.HasKey( "vignette" ) )
			PlayerPrefs.SetInt( "vignette", 1 );
		if ( !PlayerPrefs.HasKey( "language" ) )
			PlayerPrefs.SetInt( "language", 0 );
		if ( !PlayerPrefs.HasKey( "ambient" ) )
			PlayerPrefs.SetInt( "ambient", 1 );
		if ( !PlayerPrefs.HasKey( "zoombuttons" ) )
			PlayerPrefs.SetInt( "zoombuttons", 0 );
		if ( !PlayerPrefs.HasKey( "viewToggle" ) )
			PlayerPrefs.SetInt( "viewToggle", 0 );
		if ( !PlayerPrefs.HasKey( "closeWindowToggle" ) )
		{
			//default off (0) for Android
#if UNITY_ANDROID
			PlayerPrefs.SetInt( "closeWindowToggle", 0 );
#else
			PlayerPrefs.SetInt( "closeWindowToggle", 1 );
#endif
		}
		if ( !PlayerPrefs.HasKey( "excludedImports" ) )
			PlayerPrefs.SetString( "excludedImports", "" );
		if ( !PlayerPrefs.HasKey( "musicVolume" ) )//1-10
			PlayerPrefs.SetInt( "musicVolume", 5 );
		if ( !PlayerPrefs.HasKey( "ambientVolume" ) )//1-10
			PlayerPrefs.SetInt( "ambientVolume", 5 );
		if ( !PlayerPrefs.HasKey( "soundVolume" ) )//1-10
			PlayerPrefs.SetInt( "soundVolume", 7 );
		if ( !PlayerPrefs.HasKey( "roundLimitToggle" ) )
			PlayerPrefs.SetInt( "roundLimitToggle", 1 );
		if ( !PlayerPrefs.HasKey( "useFullScreen" ) )
			PlayerPrefs.SetInt( "useFullScreen", 1 );//1=true, 0=false
		if ( !PlayerPrefs.HasKey( "skipWarpIntro" ) )
			PlayerPrefs.SetInt( "skipWarpIntro", 0 );//1=true, 0=false
		if ( !PlayerPrefs.HasKey( "defaultRegularEnemyColor1" ) )
			PlayerPrefs.SetInt( "defaultRegularEnemyColor1", 0 );//0=grey
		if ( !PlayerPrefs.HasKey( "defaultRegularEnemyColor2" ) )
			PlayerPrefs.SetInt( "defaultRegularEnemyColor2", 0 );//0=grey
		if ( !PlayerPrefs.HasKey( "defaultEliteEnemyColor1" ) )
			PlayerPrefs.SetInt( "defaultEliteEnemyColor1", 0 );//0=grey
		if ( !PlayerPrefs.HasKey( "defaultEliteEnemyColor2" ) )
			PlayerPrefs.SetInt( "defaultEliteEnemyColor2", 0 );//0=grey
		if ( !PlayerPrefs.HasKey( "defaultVillainColor" ) )
			PlayerPrefs.SetInt( "defaultVillainColor", 0 );//0=grey

		//keyboard mapping
		if ( !PlayerPrefs.HasKey( "mapActivateImperials" ) )
			PlayerPrefs.SetString( "mapActivateImperials", "I" );
		if ( !PlayerPrefs.HasKey( "mapToggleCamView" ) )
			PlayerPrefs.SetString( "mapToggleCamView", "Home" );
		if ( !PlayerPrefs.HasKey( "mapToggleMapVisibility" ) )
			PlayerPrefs.SetString( "mapToggleMapVisibility", "M" );
		if ( !PlayerPrefs.HasKey( "mapNavForward" ) )
			PlayerPrefs.SetString( "mapNavForward", "W" );
		if ( !PlayerPrefs.HasKey( "mapNavBack" ) )
			PlayerPrefs.SetString( "mapNavBack", "S" );
		if ( !PlayerPrefs.HasKey( "mapNavLeft" ) )
			PlayerPrefs.SetString( "mapNavLeft", "A" );
		if ( !PlayerPrefs.HasKey( "mapNavRight" ) )
			PlayerPrefs.SetString( "mapNavRight", "D" );
		if ( !PlayerPrefs.HasKey( "mapNavCW" ) )
			PlayerPrefs.SetString( "mapNavCW", "Q" );
		if ( !PlayerPrefs.HasKey( "mapNavCCW" ) )
			PlayerPrefs.SetString( "mapNavCCW", "E" );
	}

	public static void SetDefaultKeyMaps()
	{
		Debug.Log( "SetDefaultKeyMaps()" );
		PlayerPrefs.SetString( "mapActivateImperials", "I" );
		PlayerPrefs.SetString( "mapToggleCamView", "Home" );
		PlayerPrefs.SetString( "mapToggleMapVisibility", "M" );
		PlayerPrefs.SetString( "mapNavForward", "W" );
		PlayerPrefs.SetString( "mapNavBack", "S" );
		PlayerPrefs.SetString( "mapNavLeft", "A" );
		PlayerPrefs.SetString( "mapNavRight", "D" );
		PlayerPrefs.SetString( "mapNavCW", "Q" );
		PlayerPrefs.SetString( "mapNavCCW", "E" );
	}
}
