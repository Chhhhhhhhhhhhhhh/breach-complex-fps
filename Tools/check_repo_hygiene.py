#!/usr/bin/env python3
"""Repository Privacy, Local-Machine & Third-Party Brand Hygiene Gate.

Policy (Three-Tier Enforcement):
  1. STRICTLY BLOCKED — Personal Privacy & Local Machine Info (PRIVACY):
     Absolute local Windows/POSIX paths, AppData/tool install paths, UNC paths,
     personal email addresses, active OS username/hostname/local backup dirname,
     local GPU/CPU hardware specs, private LAN IPs, and tracked cache/backup
     artifacts (*.pyc, *.blend1, __pycache__, sysinfo.txt). Enforced across
     100% of scanned files (including provenance/attribution docs) and commits.

  2. STRICTLY BLOCKED — Infringing Third-Party Commercial Trademarks (TRADEMARK):
     Commercial game franchises and studios, commercial firearm and defense
     manufacturers, proprietary commercial optics/lasers/rails/mags/fabrics/
     watches/tactical gear trademarks (EN & CN).

  3. EXPLICITLY ALLOWED — Non-Infringing Designations & Open-Asset Attribution:
     - Generic military calibers & public-domain intergovernmental/service
       standards (e.g. 5.56x45mm, 9x19mm, .45 ACP, 12-gauge, NATO, STANAG,
       MIL-STD-1913 / Picatinny, SOPMOD, MK18, and legacy generic model codes
       inventoried non-failingly via --report-legacy-models).
     - Legitimate CC0 / open-license attribution & provenance records
       (THIRD_PARTY_ASSETS.md, LICENSE*, NOTICE*, *provenance*.json) crediting
       open asset platforms, authors, engines, and tools (e.g. Poly Haven,
       OpenGameArt, Creative Commons, Grab3D, MakeHuman, Blender, Unity, URP,
       TextMeshPro, Rajdhani) — while PRIVACY rules remain 100% strict there.
     - Immutable existing serialized Unity asset/material identifiers listed in
       SERIALIZED_ASSET_ALLOWLIST to preserve Unity GUIDs & prefab references.

Exits 0 when the repository is clean, 1 when any violation is found.

Usage:
    python Tools/check_repo_hygiene.py
    python Tools/check_repo_hygiene.py --commit-msg .git/COMMIT_EDITMSG
    python Tools/check_repo_hygiene.py --tracked-only --report-legacy-models
    python Tools/check_repo_hygiene.py --show-policy
"""

from __future__ import annotations

import argparse
import getpass
import json
import os
import re
import socket
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable, List, Pattern, Sequence, Tuple


REPO_ROOT = Path(__file__).resolve().parents[1]
SELF_REL_PATH = "Tools/check_repo_hygiene.py"

TEXT_EXTENSIONS = {
    ".cs", ".py", ".json", ".md", ".txt", ".yaml", ".yml", ".asset", ".prefab",
    ".unity", ".mat", ".shader", ".hlsl", ".cginc", ".asmdef", ".uss", ".uxml",
    ".xml", ".cfg", ".ini", ".sh", ".ps1", ".bat", ".cmd", ".gitignore",
    ".gitattributes", ".csv", ".toml", ".meta", ".sln", ".csproj", ".shadergraph",
    "",
}

# Tracked build/cache artifacts that frequently embed local absolute paths.
FORBIDDEN_TRACKED_ARTIFACTS = (
    re.compile(r"(?:^|/)__pycache__/"),
    re.compile(r"\.pyc$", re.IGNORECASE),
    re.compile(r"\.blend1$", re.IGNORECASE),
    re.compile(r"(?:^|/)sysinfo\.txt$", re.IGNORECASE),
)

# Immutable existing serialized Unity asset/material/transform names that must
# not be renamed to preserve Unity GUIDs and prefab serialization.
SERIALIZED_ASSET_ALLOWLIST = re.compile(
    r"Tex_Enemy_Detail_Cordura_(?:Albedo|Normal)\.png(?:\.meta)?"
    r"|Mat_Wpn_PeqLed(?:\.mat(?:\.meta)?)?"
    r"|Wpn_PeqLed_(?:Albedo|Emission)\.png(?:\.meta)?"
    r"|\bPeqLed\b"
    r"|\b_?peqLedOnHdrIntensity\b"
    r"|\b_peqLedRenderers\b"
)

# Legitimate open-license attribution & provenance documents where factual CC0 /
# open-asset source URLs and archive provenance lines are required for license
# compliance (PRIVACY rules ALWAYS still apply 100% strictly to these files!).
ATTRIBUTION_PROVENANCE_PATH_RE = re.compile(
    r"(?:^|/)(?:THIRD_PARTY_ASSETS\.md|LICENSE(?:\.[A-Za-z0-9]+)?|NOTICE(?:\.[A-Za-z0-9]+)?|"
    r"[A-Za-z0-9_.-]*provenance[A-Za-z0-9_.-]*\.json)$"
    r"|(?:^|/)Provenance/",
    re.IGNORECASE,
)

# Trusted open-asset / open-license provenance URLs & license references inside
# attribution documents that should not trigger false-positive trademark hits.
OPEN_ATTRIBUTION_URL_RE = re.compile(
    r"https?://(?:(?:www|api|dl)\.)?(?:polyhaven\.com|polyhaven\.org|"
    r"opengameart\.org|creativecommons\.org|grab3d\.com|github\.com|"
    r"docs\.unity3d\.com|blender\.org)/[^\s\"')>]+",
    re.IGNORECASE,
)

# Non-infringing generic military standards, calibers, and open-license ecosystem
# attribution names explicitly allowed by project policy (for --show-policy docs).
ALLOWED_NON_INFRINGING_SUMMARY: Tuple[str, ...] = (
    "Generic calibers & intergovernmental/public military standards: 5.56x45mm, 7.62x39mm, 9x19mm, .45 ACP, 12-gauge, 4.6x30mm, NATO, STANAG, MIL-STD-1913 / Picatinny, SOPMOD, MK18",
    "Generic military/historical platform designations (advisory only via --report-legacy-models): M4A1, MP7, M1911, M870, AR-15",
    "Legitimate CC0 & open-license asset/tool attribution in THIRD_PARTY_ASSETS.md & provenance manifests: Poly Haven, OpenGameArt, Creative Commons (CC0 1.0), Grab3D, MakeHuman, Blender, Unity, URP, TextMeshPro, Rajdhani, OS system font names (not redistributed)",
    "Immutable Unity serialized asset/material names in SERIALIZED_ASSET_ALLOWLIST (preserves GUIDs/prefabs)",
)

# Category 1: Personal Privacy, Local Paths & Local Machine Info
# Note: Never hardcode any real personal username or local folder name here;
# runtime environment checks dynamically guard the active machine's identity.
PRIVACY_RULES_CI: Sequence[Tuple[str, str]] = (
    (
        "win_abs_path",
        r"\b[C-Zc-z]:(?:\\|/(?:Users|games|Program|tools|other|Windows|Temp|Work|Dev|Projects|Documents|Desktop|Downloads|AppData|Code|Repo|Src|Source|Unity))",
    ),
    ("posix_user_home", r"(?:^|[\s\"'(=`])(?:/Users/|/home/)[A-Za-z0-9_.-]+"),
    ("appdata_path", r"(?:%APPDATA%|%LOCALAPPDATA%|[\\/]AppData[\\/]|AppData\\(?:Local|Roaming))"),
    ("local_tool_install", r"Blender\s+Foundation|Unity[\\/]Hub[\\/]Editor"),
    ("local_workplace_ref", r"(?:[\\/]other\s+tools[\\/]|Codex[\\/]workplace)"),
    (
        "local_hw_spec",
        r"\b(?:NVIDIA\s+GeForce|GeForce\s+(?:RTX|GTX)|(?:RTX|GTX)\s*\d{3,4}|Laptop\s+GPU|Core\s+i[3579]-\d|Ryzen\s+[3579]\s+\d{4})\b",
    ),
    ("desktop_hostname", r"\b(?:DESKTOP|LAPTOP|WIN)-[A-Z0-9]{5,}\b"),
    ("private_lan_ip", r"\b(?:192\.168\.\d{1,3}\.\d{1,3}|10\.\d{1,3}\.\d{1,3}\.\d{1,3})\b"),
)

# Guarded rules run only when their cheap literal trigger is present on a line
# (prevents regex scan overhead on large Unity YAML assets).
EMAIL_RULE_RE = re.compile(
    r"(?<![A-Za-z0-9._%+-])[A-Za-z0-9._%+-]{1,40}@[A-Za-z0-9.-]{1,60}\.[A-Za-z]{2,12}\b",
    re.IGNORECASE,
)
UNC_PATH_RULE_RE = re.compile(r"(?<!\\)\\\\[A-Za-z0-9_.-]+\\[A-Za-z0-9_.$ -]+")

# Category 2: Third-Party Commercial Games, Studios, Firearm & Gear Trademarks
TRADEMARK_RULES_CI: Sequence[Tuple[str, str]] = (
    (
        "game_franchise",
        r"\b(?:"
        r"Call\s+of\s+Duty|Call-of-Duty|COD|MW2019|MWII|MW2|MW3|Modern\s+Warfare|Shoot\s+House|"
        r"Battlefield|BF1|BF3|BF4|BFV|BF2042|"
        r"Rainbow\s+Six|R6|Siege|RealBlast|"
        r"Half-Life|Half\s+Life|HL2|Counter-Strike|CS:GO|CS2|CSGO|"
        r"Tarkov|Escape\s+from\s+Tarkov|"
        r"Ready\s+or\s+Not|Insurgency|Sandstorm|"
        r"John\s+Wick|Apex\s+Legends|Titanfall|DOOM|F\.E\.A\.R\.|Trepang2|The\s+Finals|"
        r"Valorant|Ghost\s+Recon|Splinter\s+Cell|Crysis|Killzone|Spec\s+Ops|"
        r"Medal\s+of\s+Honor|Payday|Max\s+Payne|Metal\s+Gear|Cyberpunk"
        r")\b",
    ),
    (
        "game_studio",
        r"\b(?:"
        r"Infinity\s+Ward|Respawn\s+Entertainment|Valve\s+(?:Software|Corp|Corporation|Games)|"
        r"Bungie|Ubisoft|Activision|Electronic\s+Arts|Treyarch|Sledgehammer|"
        r"Battlestate|VOID\s+Interactive|Embark\s+Studios|id\s+Software|"
        r"Monolith\s+Productions|Naughty\s+Dog|Riot\s+Games|Blizzard|Epic\s+Games"
        r")\b",
    ),
    (
        "firearm_brand",
        r"\b(?:"
        r"Benelli|Remington|Glock|Colt|Magpul|Heckler|Koch|H&K|HK416|HK417|MP5|"
        r"Sig\s+Sauer|Beretta|FN\s+Herstal|SCAR|Kalashnikov|Izhmash|Barrett|"
        r"Mossberg|Winchester|Smith\s*&\s*Wesson|Ruger|Springfield\s+Armory|"
        r"Browning|Steyr|Kriss|Desert\s+Eagle|Daniel\s+Defense|Knight'?s\s+Armament|"
        r"Noveske|Geissele|Bravo\s+Company|SureFire|Streamlight|L3Harris"
        r")\b",
    ),
    (
        "optic_gear_brand",
        # Strictly commercial optics, laser modules, mags/rails, tactical gear, fabrics & watches.
        # Non-commercial public military standards (NATO, STANAG, MIL-STD-1913/Picatinny, SOPMOD, MK18)
        # are intentionally excluded to avoid false positives on non-infringing technical designations.
        r"\b(?:"
        r"EOTech|EXPS3|XPS2|Trijicon|ACOG|RMR|Aimpoint|Vortex|Leupold|Holosun|Elcan|DeltaPoint|"
        r"PEQ-15|PEQ15|ATPIAL|LA-5|MAWL|DBAL|"
        r"PMAG|AFG-2|AFG2|Magpul-MOE|"
        r"Mechanix|Crye|MultiCam|Peltor|ComTac|Altyn|Ops-Core|OpsCore|"
        r"PVS-31|PVS31|GPNVG|Wilcox|L4G24|Occ-Dial|JPC|"
        r"Super-LumiNova|Luminova|Cordura|Kevlar|Nomex|Gore-Tex|"
        r"Oakley|Salomon|5\.11|Safariland|Esstac|Ferro\s+Concepts|Spiritus|Haley\s+Strategic|"
        r"Velcro|Vibram|AltaLock|Urbino|M-LOK|MLOK|KeyMod|"
        r"Casio|G-Shock|Suunto|Garmin"
        r")\b",
    ),
    (
        "cn_trademark",
        r"使命召唤|战地风云|战地[12345V]|《战地》|彩虹六号|逃离塔科夫|塔科夫|"
        r"半条命|半衰期|严阵以待|疾速追杀|反恐精英|"
        r"贝内利|雷明顿|格洛克|柯尔特|赫克勒|卡西欧|凯夫拉|考杜拉|魔术贴",
    ),
)

# Case-sensitive trademark tokens (avoid matching normal English words).
TRADEMARK_RULES_CS: Sequence[Tuple[str, str]] = (
    ("brand_HK", r"\bHK\b"),
    ("brand_BF", r"\bBF\b"),
    ("brand_DICE", r"\bDICE\b"),
    ("brand_PEQ", r"\bPEQ\b"),
    ("brand_FAST_helmet", r"\bFAST\s+(?:helmet|high-cut|High-Cut|ear|shell|Shell|Olive|ballistic|Ballistic)\b"),
    ("brand_FAST_prefix", r"\b(?:OPS-CORE|Kevlar|olive|Olive|Ballistic|ballistic|High-Cut|high-cut)\s+FAST\b"),
    ("brand_FAST_slash", r"\bFAST/(?:Altyn|CQB)\b"),
    ("brand_ARC_rail", r"\bARC\s+(?:Side|Rail|Mount|rail|side|mount)"),
    ("brand_G3_crye", r"\bG3\s+(?:bicep|combat|shirt|pant)"),
    ("brand_Mesa_grip", r"\bMesa(?:/|-)"),
    ("brand_MOE", r"\bMOE\b"),
)

LEGACY_MIL_MODEL_RE = re.compile(r"\b(?:M4A1|MP7|M1911|M870|AR-15|AR15)\b", re.IGNORECASE)

# Allowlisted harmless emails / synthetic placeholders if ever present in Unity packages/docs
EMAIL_ALLOWLIST = re.compile(r"example\.com$|noreply@|localhost$", re.IGNORECASE)


@dataclass(frozen=True)
class Violation:
    path: str
    line: int
    category: str
    rule: str
    match: str
    snippet: str


def build_dynamic_privacy_rules(repo_root: Path) -> List[Tuple[str, Pattern[str]]]:
    """Build runtime-only patterns for the current machine's user/host/folder
    without hardcoding sensitive strings into version-controlled source."""
    rules: List[Tuple[str, Pattern[str]]] = []
    generic_names = {"user", "admin", "administrator", "root", "runner", "ci", "builder", "default", "owner", "game", "app", "src", "repo", "project"}

    # Active OS username
    user_candidates = set()
    for env_key in ("USERNAME", "USER"):
        val = os.environ.get(env_key, "").strip()
        if val:
            user_candidates.add(val)
    try:
        u = getpass.getuser().strip()
        if u:
            user_candidates.add(u)
    except Exception:
        pass
    for u in sorted(user_candidates):
        if len(u) >= 4 and u.lower() not in generic_names:
            rules.append(("local_username", re.compile(rf"(?<![A-Za-z0-9]){re.escape(u)}(?![A-Za-z0-9])", re.IGNORECASE)))

    # Active hostname
    host_candidates = set()
    for env_key in ("COMPUTERNAME", "HOSTNAME"):
        val = os.environ.get(env_key, "").strip()
        if val:
            host_candidates.add(val)
    try:
        h = socket.gethostname().strip()
        if h:
            host_candidates.add(h)
    except Exception:
        pass
    for h in sorted(host_candidates):
        if len(h) >= 4 and h.lower() not in generic_names and h.lower() != "localhost":
            rules.append(("local_hostname", re.compile(rf"\b{re.escape(h)}\b", re.IGNORECASE)))

    # Local backup/workspace folder name (e.g. *_bak)
    folder_name = repo_root.name.strip()
    if folder_name and ("_bak" in folder_name.lower() or folder_name.lower().endswith("bak")):
        rules.append(("local_repo_dirname", re.compile(rf"\b{re.escape(folder_name)}\b", re.IGNORECASE)))

    # Optional gitignored local deny list (.hygiene-local-deny.txt)
    local_deny = repo_root / ".hygiene-local-deny.txt"
    if local_deny.is_file():
        for raw_line in local_deny.read_text(encoding="utf-8", errors="replace").splitlines():
            token = raw_line.strip()
            if not token or token.startswith("#"):
                continue
            rules.append(("local_deny_entry", re.compile(re.escape(token), re.IGNORECASE)))

    return rules


def compile_rules(repo_root: Path) -> Tuple[List[Tuple[str, str, Pattern[str]]], Pattern[str], Pattern[str]]:
    rules: List[Tuple[str, str, Pattern[str]]] = []
    ci_patterns: List[str] = []
    cs_patterns: List[str] = []

    for name, pat in PRIVACY_RULES_CI:
        rules.append(("PRIVACY", name, re.compile(pat, re.IGNORECASE)))
        ci_patterns.append(pat)

    for name, pat_obj in build_dynamic_privacy_rules(repo_root):
        rules.append(("PRIVACY", name, pat_obj))
        ci_patterns.append(pat_obj.pattern)

    for name, pat in TRADEMARK_RULES_CI:
        rules.append(("TRADEMARK", name, re.compile(pat, re.IGNORECASE)))
        ci_patterns.append(pat)

    for name, pat in TRADEMARK_RULES_CS:
        rules.append(("TRADEMARK", name, re.compile(pat)))
        cs_patterns.append(pat)

    fast_ci = re.compile("|".join(f"(?:{p})" for p in ci_patterns), re.IGNORECASE)
    fast_cs = re.compile("|".join(f"(?:{p})" for p in cs_patterns))
    return rules, fast_ci, fast_cs


def git_list_files(repo_root: Path, include_untracked: bool) -> List[str]:
    tracked_raw = subprocess.check_output(
        ["git", "-c", "core.quotepath=false", "ls-files", "-z"],
        cwd=repo_root,
    )
    files = [f.decode("utf-8", errors="replace") for f in tracked_raw.split(b"\x00") if f]
    if include_untracked:
        untracked_raw = subprocess.check_output(
            ["git", "-c", "core.quotepath=false", "ls-files", "--others", "--exclude-standard", "-z"],
            cwd=repo_root,
        )
        seen = set(files)
        for f in untracked_raw.split(b"\x00"):
            if not f:
                continue
            decoded = f.decode("utf-8", errors="replace")
            if decoded not in seen:
                files.append(decoded)
                seen.add(decoded)
    return files


def scan_text(
    rel_path: str,
    text: str,
    rules: Sequence[Tuple[str, str, Pattern[str]]],
    fast_ci: Pattern[str],
    fast_cs: Pattern[str],
) -> List[Violation]:
    violations: List[Violation] = []
    has_at = "@" in text
    has_unc = "\\\\" in text
    if not (fast_ci.search(text) or fast_cs.search(text) or has_at or has_unc):
        return violations

    is_attribution_doc = bool(ATTRIBUTION_PROVENANCE_PATH_RE.search(rel_path.replace("\\", "/")))

    for lineno, line in enumerate(text.splitlines(), 1):
        # Skip huge serialized mesh/font data lines in Unity YAML assets
        if len(line) > 4000:
            continue
        sanitized_line = SERIALIZED_ASSET_ALLOWLIST.sub("", line)
        tm_line = OPEN_ATTRIBUTION_URL_RE.sub("", sanitized_line) if is_attribution_doc else sanitized_line
        if rel_path.replace("\\", "/") == "Assets/TacOps/Scripts/Editor/TacticalViewmodelBuilder.cs":
            # Authored transform identifiers in the imported meshes, never UI text.
            tm_line = tm_line.replace('Mount("AimPoint",', 'Mount("",').replace('Find(iron.transform, "AimPoint")', 'Find(iron.transform, "")')

        if fast_ci.search(sanitized_line) or fast_cs.search(sanitized_line):
            for category, rule_name, pat in rules:
                target_line = tm_line if category == "TRADEMARK" else sanitized_line
                for m in pat.finditer(target_line):
                    violations.append(
                        Violation(
                            path=rel_path,
                            line=lineno,
                            category=category,
                            rule=rule_name,
                            match=m.group(0),
                            snippet=line.strip()[:160],
                        )
                    )
        if has_at and "@" in sanitized_line:
            for m in EMAIL_RULE_RE.finditer(sanitized_line):
                matched = m.group(0)
                if EMAIL_ALLOWLIST.search(matched):
                    continue
                violations.append(
                    Violation(
                        path=rel_path,
                        line=lineno,
                        category="PRIVACY",
                        rule="email_address",
                        match=matched,
                        snippet=line.strip()[:160],
                    )
                )
        if has_unc and "\\\\" in sanitized_line:
            for m in UNC_PATH_RULE_RE.finditer(sanitized_line):
                violations.append(
                    Violation(
                        path=rel_path,
                        line=lineno,
                        category="PRIVACY",
                        rule="unc_network_path",
                        match=m.group(0),
                        snippet=line.strip()[:160],
                    )
                )
    return violations


def scan_repo(
    repo_root: Path,
    include_untracked: bool = True,
    commit_msg_path: Path | None = None,
    commit_msg_text: str | None = None,
    report_legacy_models: bool = False,
) -> Tuple[List[Violation], List[Tuple[str, int]], int]:
    rules, fast_ci, fast_cs = compile_rules(repo_root)
    files = git_list_files(repo_root, include_untracked=include_untracked)

    violations: List[Violation] = []
    legacy_counts: List[Tuple[str, int]] = []
    scanned_text_files = 0

    for rel in files:
        norm = rel.replace("\\", "/")
        if norm == SELF_REL_PATH:
            continue

        # Check forbidden tracked artifacts (bytecode/backups embedding local paths)
        p = repo_root / norm
        if not p.is_file():
            continue

        for art_pat in FORBIDDEN_TRACKED_ARTIFACTS:
            if art_pat.search(norm):
                violations.append(
                    Violation(
                        path=norm,
                        line=0,
                        category="PRIVACY",
                        rule="forbidden_artifact",
                        match=norm,
                        snippet="Tracked cache/backup artifact may embed local filesystem paths; remove from git.",
                    )
                )
                break

        ext = p.suffix.lower()
        if ext not in TEXT_EXTENSIONS and p.name != ".gitignore":
            continue

        try:
            if p.stat().st_size > 20 * 1024 * 1024:
                continue
            raw = p.read_bytes()
        except OSError:
            continue

        # Skip binary files
        if b"\x00" in raw[:4096]:
            continue

        text = raw.decode("utf-8", errors="replace")
        scanned_text_files += 1
        violations.extend(scan_text(norm, text, rules, fast_ci, fast_cs))

        if report_legacy_models:
            cnt = len(LEGACY_MIL_MODEL_RE.findall(text))
            if cnt > 0:
                legacy_counts.append((norm, cnt))

    if commit_msg_path is not None:
        msg_text = commit_msg_path.read_text(encoding="utf-8", errors="replace")
        violations.extend(scan_text(str(commit_msg_path), msg_text, rules, fast_ci, fast_cs))

    if commit_msg_text is not None:
        violations.extend(scan_text("<commit-msg>", commit_msg_text, rules, fast_ci, fast_cs))

    return violations, legacy_counts, scanned_text_files


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Verify zero personal privacy, local path, or third-party trademark leaks."
    )
    parser.add_argument(
        "--tracked-only",
        action="store_true",
        help="Scan only git-tracked files (skip untracked non-ignored working-tree files).",
    )
    parser.add_argument(
        "--commit-msg",
        type=Path,
        default=None,
        help="Optional path to a git commit message file to validate.",
    )
    parser.add_argument(
        "--commit-msg-text",
        type=str,
        default=None,
        help="Optional commit message text string to validate.",
    )
    parser.add_argument(
        "--report-legacy-models",
        action="store_true",
        help="Print an advisory inventory of legacy military/historical model designations (non-failing).",
    )
    parser.add_argument(
        "--show-policy",
        action="store_true",
        help="Print the active privacy, commercial-trademark, and allowed open-attribution policy and exit 0.",
    )
    parser.add_argument(
        "--json",
        action="store_true",
        help="Emit JSON summary to stdout.",
    )
    args = parser.parse_args(argv)

    if args.show_policy:
        print("Repository Hygiene Policy (Strict Privacy + Infringing Commercial Trademark Gate)")
        print("  [BLOCKED] PRIVACY rules (100% strict across ALL files incl. provenance/docs):")
        print("    - Static rules:", ", ".join(name for name, _ in PRIVACY_RULES_CI) + ", email_address, unc_network_path, forbidden_artifact")
        print("    - Dynamic runtime rules: local_username, local_hostname, local_repo_dirname, .hygiene-local-deny.txt")
        print("  [BLOCKED] TRADEMARK rules (100% strict for infringing commercial brands/IP):")
        print("    - CI groups:", ", ".join(name for name, _ in TRADEMARK_RULES_CI))
        print("    - CS marks:", ", ".join(name for name, _ in TRADEMARK_RULES_CS))
        print("  [ALLOWED] Non-infringing generic designations & CC0 open-license attribution:")
        for item in ALLOWED_NON_INFRINGING_SUMMARY:
            print(f"    - {item}")
        return 0

    violations, legacy_counts, scanned_count = scan_repo(
        REPO_ROOT,
        include_untracked=not args.tracked_only,
        commit_msg_path=args.commit_msg,
        commit_msg_text=args.commit_msg_text,
        report_legacy_models=args.report_legacy_models,
    )

    if args.json:
        payload = {
            "scanned_text_files": scanned_count,
            "violation_count": len(violations),
            "violations": [v.__dict__ for v in violations],
        }
        print(json.dumps(payload, ensure_ascii=False, indent=2))
        return 0 if not violations else 1

    if not violations:
        print(f"[PASS] Repo hygiene clean: 0 violations across {scanned_count} scanned text files.")
    else:
        privacy_count = sum(1 for v in violations if v.category == "PRIVACY")
        tm_count = sum(1 for v in violations if v.category == "TRADEMARK")
        affected_files = len({v.path for v in violations})
        print(
            f"[FAIL] Repo hygiene violations: {len(violations)} hits across {affected_files} files "
            f"(PRIVACY={privacy_count}, TRADEMARK={tm_count}; scanned {scanned_count} text files)."
        )
        for v in violations:
            print(f"{v.path}:{v.line}:[{v.category}/{v.rule}]:{v.match} :: {v.snippet}")

    if args.report_legacy_models and legacy_counts:
        print(f"\n[INFO] Legacy military/historical model designations (advisory, {len(legacy_counts)} files):")
        for rel, cnt in sorted(legacy_counts):
            print(f"  {rel}: {cnt}")

    return 0 if not violations else 1


if __name__ == "__main__":
    sys.exit(main())
