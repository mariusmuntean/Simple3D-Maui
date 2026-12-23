# Why the Codex Astra review ran out of quota (2026-12-07)

The code and architecture review was sent to four reviewers: Opus 5.5 medium, agy Gemini Neon High, Vibe GLM 5.3 High, and Codex `gpt-6.2-astra` high. Codex was started twice and both runs hit the ChatGPT Plus usage limit before writing anything. `-o codex.out` stayed empty, so all of that reading was lost.

## How it was called

```bash
codex exec --ignore-user-config -s read-only --ephemeral -m gpt-6.2-astra \
  -c model_reasoning_effort=high -o "$SCRATCH/review/codex.out" - < "$SCRATCH/review/codex.brief" \
  > "$SCRATCH/review/codex.log" 2>&1
```

The brief asked for a review of the whole repository (`src/`, `samples/`, `tests/`, `scripts/`, about 19k lines of C#) with up to 25 findings, every claim checked against the code and its callers.

## What the logs show

| Run | Started | Ran for | Shell calls | "tokens used" at the limit | Reset time given |
|---|---|---|---|---|---|
| 1 | 22:58 | 2.4 min | about 75 | 140,708 | Dec 8, 03:58 |
| 2 (after "quota is back") | 23:08 | 2.7 min | 77 | 142,453 | Dec 8, 04:08 |

- Both runs stopped at almost the same point, and the second run's reset time was only 10 minutes later than the first. This points to a rolling 5-hour window that was already close to empty. The quota that "came back" was only the small slice that had aged out of the window in those 10 minutes, and the second run used it up again on the same reading path.
- Neither run reached the point where it writes its answer. A whole-repo review only produces output at the very end, so when the quota runs out partway through, nothing is left.

## Causes, in order of weight

1. **The most expensive model at high effort, on the widest possible task.** Astra is the most quota-hungry Codex model: `references/models.md` estimates 6–50 messages per 5 hours on Plus, against 17–180 for `gpt-6.2-sol`. High effort adds reasoning tokens to every turn. A whole-repo sweep is the opposite of what the delegation skill recommends Astra for: "a second look at hard code", meaning a narrow and specific target.
2. **Many turns, each one resending the growing context.** Each of the 77 shell calls is a separate model turn. Most of them were `cat -n` of whole files (SceneView.cs, GpuScene.cs, MetalRenderer.cs, GlesRenderer.cs, GltfReader.cs and others), and `GpuScene.cs` and `SceneView.cs` were each read twice. The context grew to about 140k tokens. The quota appears to be charged per turn on the whole context, so the total cost is far more than the 140k tokens shown.
3. **Plugin skills still load with `--ignore-user-config`.** The model's first calls read `~/.codex/plugins/cache/openai-curated-remote/superpowers/7.0.1/skills/using-superpowers/SKILL.md` and then `dispatching-parallel-agents/SKILL.md`. Those tokens did nothing for the review, and the second skill pushes the model toward spawning subagents, each of which runs Astra on its own budget. `codex features list` reports `plugins` and `multi_agent` as enabled by default, and `--ignore-user-config` does not switch them off. The log does not show whether a subagent was actually spawned.
4. **The quota was already low before this session.** Codex was used earlier the same evening, and the Plus subscription ends on 2026-12-09. A first run that hit the limit after 2.4 minutes means little allowance was left to begin with.

## What to do differently

- Use `gpt-6.2-sol` at medium or high effort for broad reviews. Keep Astra for one hard file or one bug hunt.
- Split a repo-wide review into slices with separate runs, for example `src/Simple3D.Core`, `src/Simple3D.Maui`, `samples/`, then `tests/` plus `scripts/`. Each slice delivers its findings even if a later slice hits the limit.
- Turn off the extras: `--disable plugins --disable multi_agent`. The brief should also say: "Do not read skill files; do not spawn subagents."
- Ask for findings as soon as they are found ("write each finding as soon as you have verified it") so that partial work survives. Prefer `rg -n` and line ranges (`sed -n` is not allowed; use `head`/`tail` ranges) over `cat` of whole files.
- Check the remaining allowance before starting a large Astra run (`/status` in the Codex TUI). If a run hits the limit, wait for the reset time it reports before retrying. Retrying right away only spends the few minutes that have aged out of the rolling window.
