# M0 step 2 record (2026-11-05)

How the normative docs in [`../../design/`](../../design/README.md) and [`../../grammar-spec/`](../../grammar-spec/README.md)
were written. The docs themselves, with their "Review items" appendices, and [`../decisions.md`](../decisions.md) are the
authoritative record. This folder keeps the working material.

| Path | Content |
|---|---|
| [`agents.md`](agents.md) | Verbatim briefs, forwarded messages and final reports of the ten agents that applied the reviews, with their usage. Generated from the session transcript by [`extract_m0_step2_record.py`](../../../tools/planning/extract_m0_step2_record.py). |
| [`../../../tools/planning/m0_step2.py`](../../../tools/planning/m0_step2.py) | `render` wrote the verbatim baselines; `check` verifies the grammar spec and writes `reconciliation.md`. |
| [`../../../tools/planning/lint_markdown.py`](../../../tools/planning/lint_markdown.py) | Finds `<` that GitHub would swallow as an HTML tag. |
| [`../../../tools/planning/m0_step2/`](../../../tools/planning/m0_step2/) | The one-off scripts that restored the notices and applied the user's answers, and the lexer agent's numeric-junk fuzzer (302,676 cases, 0 mismatches). |

## How the step ran

1. **Checks**: the .NET SDK installed is `11.0.100-rc.3.26522.148` (the plan pins rc.1); WSL `Ubuntu-26.04` has bison
   3.8.2, flex 2.6.4, gcc 15.2, make 4.4.1, perl and pkg-config.
2. **Baselines**: `m0_step2.py render` copied the 15 grammar-spec results and the 5 design results verbatim into
   `docs/`, with every review item listed as pending.
3. **Review application**: ten agents worked in parallel (five on three chunks each, five on one design each). The
   review won over the spec and the plan over both. Agents edited only their own files and reported cross-file
   items, which were forwarded to the agent concerned or applied afterwards by the main session.
4. **Main session**: cross-chunk and cross-document fixes; the notices lists the render had dropped; a comment-aware
   reconciliation against gram.y (59 live `%prec` uses, 94 check sites, 4 WARNING sites); corrections of
   planning-time facts in the plan; and eight open questions, which the user answered one by one.
5. **Commits**: `dc96549` (the docs), `3e418f4` (the user's answers), and the commit that added this record.

## The session

- Claude Code session `5b1c8078-746d-49c4-b8f3-2e7e7b88cd9f`, run in the repository folder. Resume it with
  `claude --resume 5b1c8078-746d-49c4-b8f3-2e7e7b88cd9f` from that folder.
- Transcripts are now kept for five years. On 2026-11-05 the user set `cleanupPeriodDays` to 1825 in
  `~/.claude/settings.json`, after the 30-day default had deleted the planning session's transcript.
- A local backup of the transcript, the ten subagent transcripts and the scratchpad is in the gitignored
  `artifacts/m0-step2-archive/`, laid out like `artifacts/planning-archive/`. It is not committed, because it is large
  and holds account context.
