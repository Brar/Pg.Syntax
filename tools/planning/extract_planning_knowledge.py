#!/usr/bin/env python3
"""Extract the planning knowledge (research reports, workflow agent results, workflow
scripts and return values) from Claude Code's session storage into docs/planning/.

Everything is copied verbatim; Markdown files are deterministic renderings of the raw
JSON results, which are written next to them. Re-running the script with the same
sources produces identical output.

Usage: python tools/planning/extract_planning_knowledge.py [--repo PATH]
"""

from __future__ import annotations

import argparse
import json
import re
import shutil
from pathlib import Path

SESSION = "ac014b82-b19b-4513-9116-af6a969819be"
HOME = Path.home()
PROJECT_DIR = HOME / ".claude" / "projects" / "C--Users-brar-dev-PostgreSQL-Parser" / SESSION
SCRIPTS_DIR = (HOME / ".claude" / "projects" / "C--Users-brar-dev-PostgreSQL-Parser-refs-postgresql"
               / SESSION / "workflows" / "scripts")
TASKS_DIR = HOME / "AppData" / "Local" / "Temp" / "claude" / "C--Users-brar-dev-PostgreSQL-Parser" / SESSION / "tasks"

# Research agents launched with the Agent tool (final report = last assistant text).
RESEARCH = [
    ("a097885aac948c33b", "roslyn-parser-architecture", "Roslyn parser architecture briefing"),
    ("afc24cb0456611567", "gram-y-porting-hazards", "gram.y porting-hazard inventory"),
    ("adcd1ea24fbf2ec08", "sql-test-corpora", "PostgreSQL SQL test corpora survey"),
    ("a2e6d285ca82aa52b", "plan-critique", "Critique of the draft plan and designs for the hard parts"),
]

# Workflows: (run id, name, background task id holding the workflow return value).
WORKFLOWS = [
    ("wf_3ad0fb3a-362", "gram19-rd-spec", "w78vgidpk"),
    ("wf_15eeea19-233", "pgparser-crosscut-design", "wawgaefpe"),
    ("wf_0fa7196a-8da", "pl-plugin-design", "w0kflsmd9"),
    ("wf_a2b954c0-e7d", "editable-tree-design", "w6j448xzr"),
    ("wf_d78eddb4-3f7", "plan-final-review", "ww277umpe"),
]


def natural_key(text: str) -> list:
    return [int(t) if t.isdigit() else t.lower() for t in re.split(r"(\d+)", text)]


def slug(text: str) -> str:
    s = re.sub(r"[^A-Za-z0-9]+", "-", text).strip("-").lower()
    return s or "agent"


def last_assistant_text(transcript: Path) -> str:
    text = ""
    with transcript.open(encoding="utf-8") as f:
        for line in f:
            o = json.loads(line)
            if o.get("type") != "assistant":
                continue
            content = (o.get("message") or {}).get("content")
            if not isinstance(content, list):
                continue
            parts = [c.get("text", "") for c in content if c.get("type") == "text"]
            if any(p.strip() for p in parts):
                text = "\n".join(parts)
    return text


def indent_continuation(text: str, prefix: str) -> str:
    lines = text.splitlines() or [""]
    return lines[0] + "".join("\n" + prefix + ln if ln else "\n" for ln in lines[1:])


def render(value, level: int, key: str | None = None) -> list[str]:
    """Render a JSON value as Markdown, keeping all text verbatim."""
    out: list[str] = []
    hashes = "#" * min(level, 6)
    if isinstance(value, dict):
        if key is not None:
            out += [f"{hashes} {key}", ""]
        for k, v in value.items():
            if isinstance(v, (str, int, float, bool)) or v is None:
                if isinstance(v, str) and ("\n" in v or len(v) > 120):
                    out += [f"{'#' * min(level + 1, 6)} {k}", "", v, ""]
                else:
                    out += [f"**{k}**: {json.dumps(v, ensure_ascii=False) if not isinstance(v, str) else v}", ""]
            else:
                out += render(v, level + 1, k)
    elif isinstance(value, list):
        if key is not None:
            out += [f"{hashes} {key} ({len(value)})", ""]
        if all(isinstance(x, str) for x in value):
            for x in value:
                out.append("- " + indent_continuation(x, "  "))
            out.append("")
        else:
            for i, x in enumerate(value, 1):
                if isinstance(x, dict):
                    out += [f"{'#' * min(level + 1, 6)} {key or 'item'} [{i}]", ""]
                    for k, v in x.items():
                        if isinstance(v, str):
                            if "\n" in v or len(v) > 120:
                                out += [f"**{k}**:", "", v, ""]
                            else:
                                out += [f"**{k}**: {v}", ""]
                        elif isinstance(v, (int, float, bool)) or v is None:
                            out += [f"**{k}**: {json.dumps(v)}", ""]
                        else:
                            out += render(v, level + 2, k)
                elif isinstance(x, list):
                    out += render(x, level + 1, f"{key or 'item'} [{i}]")
                else:
                    out.append("- " + indent_continuation(str(x), "  "))
            out.append("")
    else:
        if key is not None:
            out += [f"**{key}**: {value}", ""]
        else:
            out += [str(value), ""]
    return out


def write(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", encoding="utf-8", newline="\n") as f:
        f.write(text if text.endswith("\n") else text + "\n")


def extract_research(out_dir: Path) -> list[str]:
    index = []
    for agent_id, name, title in RESEARCH:
        transcript = PROJECT_DIR / "subagents" / f"agent-{agent_id}.jsonl"
        meta_path = PROJECT_DIR / "subagents" / f"agent-{agent_id}.meta.json"
        meta = json.loads(meta_path.read_text(encoding="utf-8")) if meta_path.exists() else {}
        text = last_assistant_text(transcript)
        header = [
            f"# {title}",
            "",
            f"> Verbatim final report of the `{meta.get('agentType', '?')}` agent "
            f"\"{meta.get('description', '')}\" (agent `{agent_id}`), produced during planning on 2026-10-01.",
            "> Line numbers refer to the working-tree checkout at that time (master = 20devel) unless stated otherwise.",
            "",
            "",
        ]
        write(out_dir / f"{name}.md", "\n".join(header) + text)
        index.append(f"| [{title}]({name}.md) | `{meta.get('agentType', '?')}` | {meta.get('description', '')} |")
    return index


def extract_workflow(run_id: str, name: str, task_id: str, out_dir: Path) -> list[str]:
    wf_dir = PROJECT_DIR / "subagents" / "workflows" / run_id
    journal = wf_dir / "journal.jsonl"
    started: dict[str, dict] = {}
    phases: list[str] = []
    results: list[tuple[str, dict]] = []
    with journal.open(encoding="utf-8") as f:
        for line in f:
            o = json.loads(line)
            if o.get("type") == "started":
                started[o["agentId"]] = o
                if o.get("phase", "") not in phases:
                    phases.append(o.get("phase", ""))
            elif o.get("type") == "result":
                results.append((o["agentId"], o["result"]))

    # Stable, readable order: by phase (first-start order), then by label with numbers compared numerically.
    def order(item: tuple[str, dict]) -> tuple:
        info = started.get(item[0], {})
        phase = info.get("phase", "")
        return (phases.index(phase) if phase in phases else len(phases), natural_key(info.get("label", item[0])))

    results.sort(key=order)

    target = out_dir / name
    agents_dir = target / "agents"
    agents_dir.mkdir(parents=True, exist_ok=True)

    script = SCRIPTS_DIR / f"{name}-{run_id}.js"
    if script.exists():
        shutil.copyfile(script, target / "script.js")

    task_output = TASKS_DIR / f"{task_id}.output"
    if task_output.exists():
        data = json.loads(task_output.read_text(encoding="utf-8"))
        write(target / "workflow-result.json", json.dumps(data.get("result", data), ensure_ascii=False, indent=2))

    rows = []
    for n, (agent_id, result) in enumerate(results, 1):
        info = started.get(agent_id, {})
        label = info.get("label", agent_id)
        phase = info.get("phase", "")
        base = f"{n:02d}-{slug(label)}"
        write(agents_dir / f"{base}.json", json.dumps(result, ensure_ascii=False, indent=2))
        md = [
            f"# {name} / {label}",
            "",
            f"> Verbatim rendering of agent `{agent_id}` (phase: {phase or 'n/a'}) from workflow run `{run_id}`.",
            f"> Raw result: [`{base}.json`]({base}.json). Review fixes from later agents are NOT applied here.",
            "",
        ]
        md += render(result, 2)
        write(agents_dir / f"{base}.md", "\n".join(md))
        rows.append(f"| {n} | [{label}](agents/{base}.md) | {phase} | `{agent_id}` |")

    readme = [
        f"# Workflow `{name}` (run `{run_id}`)",
        "",
        "- `script.js`: the workflow script that produced these results.",
        "- `workflow-result.json`: the value the workflow returned to the main session (a summary).",
        "- `agents/`: every agent's full result, as raw JSON and as a verbatim Markdown rendering.",
        "",
        "| # | Agent | Phase | Agent id |",
        "|---|---|---|---|",
        *rows,
    ]
    write(target / "README.md", "\n".join(readme))
    return [f"| [{name}]({name}/README.md) | `{run_id}` | {len(results)} |"]


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", default=str(Path(__file__).resolve().parents[2]))
    args = parser.parse_args()
    planning = Path(args.repo) / "docs" / "planning"

    research_rows = extract_research(planning / "research")
    write(planning / "research" / "README.md", "\n".join([
        "# Research reports (planning, 2026-10-01)",
        "",
        "| Report | Agent type | Task |",
        "|---|---|---|",
        *research_rows,
    ]))

    workflow_rows = []
    for run_id, name, task_id in WORKFLOWS:
        workflow_rows += extract_workflow(run_id, name, task_id, planning / "workflows")
    write(planning / "workflows" / "README.md", "\n".join([
        "# Planning workflows",
        "",
        "| Workflow | Run | Agent results |",
        "|---|---|---|",
        *workflow_rows,
    ]))
    print(f"Wrote planning knowledge to {planning}")


if __name__ == "__main__":
    main()
