---
name: nightreign-character
description: Plan and implement a new playable Nightfarer in a separate slot with Nightreign Character Framework. Use for character design interviews, vanilla-based prototypes, stats, abilities, Elden Ring armor imports, custom models, or resuming a recorded character development stage.
---

# Create a Nightreign character

Reply in the developer's language. Add a playable slot and keep all ten original Nightfarers available. The framework provides the shared builder and `hero_select.dll`. Keep the character pack, its HKS, and any character-specific DLL in the character project. Cuervo is a reference implementation.

## Start

1. If the developer points to a plan or asks to continue, find the character's plan and follow [Implementation session](#implementation-session). If several plans could match, ask which character to open.
2. For a new character, ask for a short pitch covering the name, theme, and intended playstyle. Locate the framework checkout and any existing character pack. Read their repository instructions. Use the [framework workflow](references/framework.md) to locate the current build entry points.
3. Outline the likely stages. Interview the developer in short rounds. Ask numbered questions about decisions they can make now, suggest a default for each open choice, and use their answers to decide what to ask next. Reuse answers they already gave and check the repository for technical facts.
4. Save the agreed plan in the character project using the [plan template](references/plan-template.md). Give the developer the plan path, the first stage, and a prompt to start the next session. End the interview session once the plan is saved.

## Interview

- **Concept and donor.** Clarify the role, combat tempo, starting weapon, signature strength, and trade-off. Suggest a vanilla donor with suitable posture, body type, equipment, or mechanics. The donor provides a starting point and remains playable in its original slot.
- **Abilities.** Ask whether the developer supplies the designs, the agent proposes two or three feasible options, or they choose an approach for each ability. For the passive ability, character skill, and ultimate art, record the trigger, effect, targets, cost or cooldown, and interruption conditions. Identify which behavior can be tested with vanilla components and which requires HKS, animations, or native code. Record deferred decisions in the plan.
- **Stats.** Ask separately whether to inherit the donor's stats, use developer-supplied values, ask the agent to propose values, or combine those approaches. Use the [vanilla stat reference](references/stats.md) for custom values. Discuss levels 1, 2, 12, and 15, two comparable Nightfarers, intended weaknesses, and displayed grades. Confirm the numbers before applying them.
- **Appearance.** Use vanilla body and equipment for the first stage. Ask whether to keep that appearance, port Elden Ring armor later, or integrate a custom model. Explain that game-quality models require dedicated 3D art work and a prepared model from an agreed source. The agent can help integrate the asset. See [appearance](references/appearance.md) for inputs and acceptance checks.
- **Testing.** Ask whether to enable scripted in-game checks. Offer a manual playtest by the developer or an agent-run smoke test with their agreement. Say, "If the AI launches the game, reviews screenshots, and repeats runs, it will use noticeably more of your usage allowance." In manual mode, the agent builds and verifies the package within the agreed scope and the developer launches the game. See [testing](references/testing.md) for the available checks.
- **Optional features.** Add relics, garbs, co-op, and compatibility with other mods when requested. Agree on the target profiles for co-op or third-party mod support.

## Implementation session

1. Read the plan, check the Git working tree, and review the previous stage's results. Use the stage the developer selected or the next stage in the plan if they asked to continue. If it depends on an outstanding check, resolve it first or record the work that can proceed independently.
2. Work on the selected stage. Start with a vanilla baseline and verify that the character's separate slot can be selected and persists. Add the agreed stats and abilities in small increments. If the plan includes Elden Ring armor and a custom model, integrate them in separate stages in that order. A verified vanilla baseline is enough to start a custom model stage when the armor port was skipped. Add optional features after the base character works.
3. Verify the actual package and record build verification and in-game results separately. When the developer owns the playtest, leave concrete steps and expected results, and mark the stage as awaiting that check. Compare against the last known-good build if a regression appears.
4. Update the same plan with completed work, checks and their profiles, open issues, reproduction steps, and where to resume.
