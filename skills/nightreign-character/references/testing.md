# Build verification and playtesting

## Agree on a test mode and record it in the plan

| Mode | What happens |
|---|---|
| Build only | The agent runs the builder and available package checks within scope. In-game checks remain pending. |
| Manual playtest | The developer launches the game. The agent provides the exact profile, steps, and expected results, then records the developer's findings. |
| Agent-run smoke test | After the developer agrees, the agent runs scripts on an interactive Windows desktop, reviews screenshots and logs, and records what it observed in-game. Explain that screenshots, analysis, and repeated runs will use noticeably more of the developer's usage allowance. |

## What to verify

Record versions, the output directory, and the result of `NrHeroBuilder verify`. Check that the profile points to the actual candidate package, including any required HKS, DLLs, and animations. If packaging an archive, compare its contents with the candidate used for testing. Keep the last known-good build for comparison.

For playtesting, use an offline ME3 profile with `start_online = false`, a dedicated test save, and a backup of the save used for testing. Check the resolved package and runtime paths. Verify the separate slot, the active Nightfarer in the Roundtable Hold, availability of the original Nightfarers, and selection persistence after restart. Check stats in a fresh expedition. For abilities, test the effect, timing, resource use, interruption, return of player control, and actual hitbox where relevant. Run a separate two-client test for co-op.

## Smoke-test scripts

The bundled `game-input.ps1`, `select-hero.ps1`, and screen detector `game_state.py` adapt scripts from the framework before the repository split (commit `e12e8ad`). They send input, detect menu states, and capture screenshots. Verify the name, portrait, active character, and combat effects using observations and logs. A screenshot of the grid confirms that the selection screen opened.

1. Use Windows x64, an interactive desktop, PowerShell, and Python with Pillow. Create a local directory for results and reference images. Start the agreed offline ME3 profile using `launch -p` with the exact profile path or follow the framework's installation instructions to open the profile. Check the launch log and enter the Roundtable Hold through the visible menu. The developer can perform this step. Fill the primary display with the game because the detector captures the entire primary screen. Keep the resolution, key bindings, HUD, and language consistent between calibration and testing.
2. Capture two screenshots from that profile, one of the Roundtable Hold with menus closed and one of the character selection screen. Use captures that match the current menu layout and prompts. Keep them in the local test directory. From the skill directory, set `$python` to the working Python executable and `$refs` to the local reference directory.

   ```powershell
   & $python -c 'from PIL import Image, ImageGrab'
   & $python .\scripts\game_state.py --refs $refs --learn hub --image $hubImage
   & $python .\scripts\game_state.py --refs $refs --learn charselect --image $selectImage
   ```

3. From the hub, run `& .\scripts\select-hero.ps1 -Action Open -Refs $refs -Screenshot $menuShot -Python $python` and inspect the screenshot. For different bindings, pass the corresponding `-OpenSequence`.
4. Use the current highlight and grid to determine the input sequence, then run `& .\scripts\select-hero.ps1 -Action Navigate -Navigate $keys -Refs $refs -Screenshot $selectionShot -Python $python`. Pass the keys as one string, for example `-Navigate 'Down,Left'`. Inspect the screenshot and check the highlighted character by name before running `& .\scripts\select-hero.ps1 -Action Confirm -Refs $refs -Screenshot $hubAfterShot -Python $python`. Use `-ConfirmSequence` for different bindings.
5. Inspect the hub screenshot and the profile log. Reopen selection or restart through the same profile to check persistence. If the window loses focus, the references differ from the current display, or the result is ambiguous, restore the test conditions or hand the check to the developer. Keep the detector threshold and record the last confirmed screen.

Automate a short, repeatable scenario. For a new jump, teleport, or combo, agree on one targeted run and the observations that would confirm it. If the interactive desktop or required references are unavailable, mark the in-game check as awaiting a manual playtest.
