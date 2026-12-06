# Character plan and session handoff

Save the plan as `docs/<character-name>-plan.md` in the character project. Use the developer's chosen name in both the heading and file name. Replace spaces with hyphens and remove characters the filesystem rejects while keeping the name recognizable. Check for an existing plan before creating one.

## Plan contents

1. **Concept and gameplay loop.** Record the name, role, signature strength and trade-off, `cloneFrom`, starting weapon, languages, and agreed scope of the first playable version.
2. **Design decisions.** Record separate choices for abilities and stats. For the three abilities, capture activation and exit conditions, effect, and testable edge cases. For stats, record reference characters, all four level rows or explicit inheritance, grades, and reasons for deviations. Record the appearance path, required source assets, and deferred decisions.
3. **Environment.** Record the project locations or how to resolve them, the game version and calibration, the framework and ME3 versions, and paths to the hero pack and registry. When available, add the GUID, exact ME3 profile, test save, build output directory, and test mode. Keep local paths and results in the developer's project.
4. **Stages.** For each stage, list the expected result, dependencies, changes, checks, current status, and playtest owner. Use statuses such as planned, in progress, awaiting playtest, verified, and blocked. Include the stages required for this character.
5. **Progress log.** Record the last working build, verified artifact or commit if available, build and playtest results, known regressions, and the next step.

Provide a ready-to-paste prompt for the next chat. Use `$nightreign-character` in Codex or `@nightreign-character` in OpenCode, followed by "Open the plan at <absolute plan path> and complete <stage>." Name the stage even when the remaining work is a playtest.
