//! `cargo xtask gate --rid <rid> [--parity <file>]` (spec 26 FR-NAT-190, FR-NAT-191 and section 6.4).
//!
//! Builds the release library, lets the render suite of the benchmarks (spec 35) time both backends on this computer,
//! and decides from the medians of each page and from the report of the parity job whether the core is on by default on
//! the RID. A decision against the core is a result, not a failure of the command. The table
//! that ships is written by `powersharp-bench native-gate` (spec 35 section 6.4, D-198).

use std::fmt::Write as _;
use std::path::{Path, PathBuf};
use std::process::Command;

use crate::json::{self, Json};
use crate::rids::{self, Rid};
use crate::stats;
use crate::tool::{self, Failure, Outcome};

/// The least warm-up renders of each page and backend.
const WARMUPS: u64 = 3;
/// The least timed renders of each page and backend. The harness takes more where the times scatter.
const RENDERS: usize = 15;
/// What the harness puts behind the ID of a page for the native backend.
const NATIVE_SUFFIX: &str = ".native";

/// The medians of one page in milliseconds.
#[derive(Debug, Clone, PartialEq)]
pub struct Page {
    /// The ID of the benchmark of the managed backend.
    pub id: String,
    /// The median of the managed backend.
    pub managed: f64,
    /// The median of the native backend.
    pub native: f64,
}

/// What the gate found for a RID.
#[derive(Debug, Clone, PartialEq)]
pub struct Evaluation {
    /// The pages that both backends rendered.
    pub pages: Vec<Page>,
    /// The speedup of spec 26 section 6.4.
    pub speedup: f64,
    /// Why parity does not count as passed, or `None` when it passed.
    pub parity_problem: Option<String>,
    /// Whether the core is on by default.
    pub enabled: bool,
}

/// The number at `key` of a benchmark result.
fn number(value: &Json) -> Option<f64> {
    match value {
        Json::Number(text) => text.parse().ok(),
        _ => None,
    }
}

fn text<'a>(value: &'a Json, key: &str) -> Result<&'a str, String> {
    value
        .get(key)
        .and_then(Json::as_str)
        .ok_or_else(|| format!("`{key}` is missing"))
}

/// The median of one result, after the checks that make it count: the RID, the commit, the backend and the number of
/// renders.
fn median_of(
    result: &Json,
    id: &str,
    rid: &str,
    commit: &str,
    backend: &str,
) -> Result<f64, String> {
    let problem = |what: String| format!("{id}: {what}");
    let environment = result
        .get("environment")
        .ok_or_else(|| problem("`environment` is missing".to_owned()))?;
    for (found, expected) in [
        (text(environment, "rid"), rid),
        (text(result, "commitSha"), commit),
        (text(result, "backend"), backend),
    ] {
        let found = found.map_err(problem)?;
        if found != expected {
            return Err(problem(format!(
                "measured for `{found}` and not `{expected}`"
            )));
        }
    }
    let warmups = result
        .get("warmupIterations")
        .and_then(Json::as_u64)
        .unwrap_or(0);
    let samples: Vec<f64> = result
        .get("sampleMs")
        .and_then(Json::as_array)
        .unwrap_or_default()
        .iter()
        .filter_map(number)
        .collect();
    if warmups < WARMUPS || samples.len() < RENDERS {
        return Err(problem(format!(
            "{warmups} warm-up and {} timed renders, but the gate needs {WARMUPS} and {RENDERS}",
            samples.len()
        )));
    }
    stats::median(&samples).ok_or_else(|| problem("a time is no number".to_owned()))
}

/// The pages that the result file of the harness has for both backends.
///
/// # Errors
///
/// Returns what is wrong with the file: no pair of backends, another RID or commit, or too few renders.
pub fn pages(results: &str, rid: &str, commit: &str) -> Result<Vec<Page>, String> {
    let file = json::parse(results)?;
    let results = file
        .get("results")
        .and_then(Json::as_array)
        .ok_or("the result file has no `results`")?;
    let find = |id: &str| results.iter().find(|result| text(result, "id") == Ok(id));
    let mut pages = Vec::new();
    for native in results {
        let native_id = text(native, "id")?;
        let Some(id) = native_id.strip_suffix(NATIVE_SUFFIX) else {
            continue;
        };
        let managed =
            find(id).ok_or_else(|| format!("{native_id} has no result of the managed backend"))?;
        pages.push(Page {
            id: id.to_owned(),
            managed: median_of(managed, id, rid, commit, "managed")?,
            native: median_of(native, native_id, rid, commit, "native")?,
        });
    }
    if pages.is_empty() {
        return Err("the native backend rendered no page; was its library found?".to_owned());
    }
    Ok(pages)
}

/// Why a report of the parity job (`parity-report.json`) does not say that this commit passed on this RID; `None` when it
/// does.
#[must_use]
pub fn parity_problem(report: &str, rid: &str, commit: &str) -> Option<String> {
    let check = || -> Result<(), String> {
        let report = json::parse(report)?;
        for (key, expected) in [("rid", rid), ("commit", commit)] {
            let found = text(&report, key)?;
            if found != expected {
                return Err(format!(
                    "the report is of `{found}` and not of `{expected}`"
                ));
            }
        }
        let pages = report
            .get("pages")
            .and_then(Json::as_array)
            .ok_or("`pages` is missing")?;
        let passed = pages
            .iter()
            .filter(|page| page.get("passed") == Some(&Json::Bool(true)))
            .count();
        if pages.is_empty() {
            Err("the report has no page".to_owned())
        } else if passed < pages.len() {
            Err(format!(
                "{} of {} pages failed",
                pages.len() - passed,
                pages.len()
            ))
        } else {
            Ok(())
        }
    };
    check().err()
}

/// Puts the times and the parity result together.
///
/// # Errors
///
/// Returns a message when a time is not above zero.
pub fn evaluate(pages: Vec<Page>, parity_problem: Option<String>) -> Result<Evaluation, String> {
    let times: Vec<(f64, f64)> = pages
        .iter()
        .map(|page| (page.managed, page.native))
        .collect();
    let speedup = stats::speedup(&times).ok_or("a page has a time that is not above zero")?;
    Ok(Evaluation {
        enabled: stats::enabled(speedup, parity_problem.is_none()),
        pages,
        speedup,
        parity_problem,
    })
}

/// The table for the log.
#[must_use]
pub fn describe(rid: &str, evaluation: &Evaluation) -> String {
    let mut out = String::from("page | managed ms | native ms | speedup\n");
    for page in &evaluation.pages {
        // Writing to a string does not fail.
        let _ = writeln!(
            out,
            "{} | {:.3} | {:.3} | {:.2}",
            page.id,
            page.managed,
            page.native,
            page.managed / page.native
        );
    }
    let _ = writeln!(
        out,
        "speedup {:.3} (needed {:.1}), parity {}",
        evaluation.speedup,
        stats::ENABLE_AT,
        evaluation
            .parity_problem
            .as_ref()
            .map_or_else(|| "passed".to_owned(), |why| format!("not passed: {why}"))
    );
    let _ = write!(
        out,
        "{rid}: {}",
        if evaluation.enabled {
            "enabled"
        } else {
            "disabled"
        }
    );
    out
}

/// The commit of the sources; the report of another commit does not count. Changes that are not committed would be
/// measured under the name of a commit without them.
fn commit(root: &Path) -> Result<String, Failure> {
    let git = |arguments: &[&str], what: &str| {
        let mut command = Command::new("git");
        command.current_dir(root).args(arguments);
        tool::capture(&mut command, what)
    };
    if !git(
        &[
            "status",
            "--porcelain",
            "--untracked-files=no",
            "--",
            "native",
            "src",
        ],
        "git status",
    )?
    .trim()
    .is_empty()
    {
        eprintln!(
            "xtask: warning: `native` or `src` has changes that are not committed; the result belongs to no commit"
        );
    }
    Ok(git(&["rev-parse", "HEAD"], "git rev-parse")?
        .trim()
        .to_owned())
}

/// Measures and decides.
///
/// # Errors
///
/// Returns a [`Failure`] for a RID other than that of this computer, when the build or the benchmarks fail, and when the
/// results cannot be judged.
pub fn run(rid: Rid, parity: Option<PathBuf>) -> Outcome {
    if rids::host().is_none_or(|host| host.rid != rid.rid) {
        return Err(Failure::new(format!(
            "`gate --rid {0}` times the backends, so it must run on a computer with the RID {0}",
            rid.rid
        )));
    }
    let native = tool::native_root();
    let root = native.parent().unwrap_or(&native).to_path_buf();
    let commit = commit(&root)?;

    // The benchmarks load the library from here.
    tool::run(
        tool::cargo().args([
            "build",
            "--release",
            "--locked",
            "--package",
            "powersharp-render",
        ]),
        "the build of the library",
    )?;

    let out = native.join("target").join("gate").join(rid.rid);
    let mut suite = Command::new("dotnet");
    suite
        .current_dir(&root)
        .args([
            "run",
            "--project",
            "benchmarks/PowerSharp.Benchmarks",
            "-c",
            "Release",
            "--",
            "run",
            "--category",
            "render",
            "--out",
        ])
        .arg(&out);
    tool::run(&mut suite, "the render suite")?;

    let read = |path: &Path| {
        std::fs::read_to_string(path)
            .map_err(|error| Failure::new(format!("{}: {error}", path.display())))
    };
    let pages = pages(&read(&out.join("results.json"))?, rid.rid, &commit).map_err(Failure::new)?;
    let report = parity.unwrap_or_else(|| root.join("artifacts/parity/parity-report.json"));
    let problem = match std::fs::read_to_string(&report) {
        Ok(text) => parity_problem(&text, rid.rid, &commit),
        Err(error) => Some(format!("{}: {error}", report.display())),
    };
    let evaluation = evaluate(pages, problem).map_err(Failure::new)?;
    println!("{}", describe(rid.rid, &evaluation));
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    const RID: &str = "linux-x64";
    const COMMIT: &str = "0123abc";

    fn result(id: &str, backend: &str, warmups: u64, times: &[f64]) -> String {
        format!(
            r#"{{"id":"{id}","backend":"{backend}","commitSha":"{COMMIT}","environment":{{"rid":"{RID}"}},"warmupIterations":{warmups},"medianMs":999,"sampleMs":{times:?}}}"#
        )
    }

    fn file(results: &[String]) -> String {
        format!(
            r#"{{"schemaVersion":"1.0","results":[{}]}}"#,
            results.join(",")
        )
    }

    fn report(rid: &str, commit: &str, passed: &[bool]) -> String {
        let pages: Vec<String> = passed
            .iter()
            .map(|passed| format!(r#"{{"corpus":"a","page":0,"passed":{passed}}}"#))
            .collect();
        format!(
            r#"{{"schemaVersion":1,"rid":"{rid}","commit":"{commit}","pages":[{}]}}"#,
            pages.join(",")
        )
    }

    #[test]
    fn pages_are_those_of_both_backends_with_the_medians_of_their_samples() {
        // One slow render of the 15 does not move a median.
        let mut managed = vec![30.0; 15];
        managed[3] = 900.0;
        let found = pages(
            &file(&[
                result("render.1080p", "managed", 3, &managed),
                result("render.1080p.native", "native", 5, &[10.0; 16]),
                result("encode.png.1080p", "managed", 3, &[1.0; 15]),
            ]),
            RID,
            COMMIT,
        )
        .unwrap();

        assert_eq!(
            found,
            [Page {
                id: "render.1080p".to_owned(),
                managed: 30.0,
                native: 10.0
            }]
        );
    }

    #[test]
    fn results_that_do_not_count_are_refused() {
        let managed = result("a", "managed", 3, &[1.0; 15]);
        let native = result("a.native", "native", 3, &[1.0; 15]);
        let both = file(&[managed.clone(), native.clone()]);
        for (text, rid, commit, expected) in [
            (file(&[]), RID, COMMIT, "rendered no page"),
            (
                file(std::slice::from_ref(&managed)),
                RID,
                COMMIT,
                "rendered no page",
            ),
            (
                file(std::slice::from_ref(&native)),
                RID,
                COMMIT,
                "no result of the managed",
            ),
            (both.clone(), "win-x64", COMMIT, "not `win-x64`"),
            (both, RID, "fff", "not `fff`"),
            (
                file(&[managed.clone(), result("a.native", "native", 2, &[1.0; 15])]),
                RID,
                COMMIT,
                "2 warm-up",
            ),
            (
                file(&[managed, result("a.native", "native", 3, &[1.0; 14])]),
                RID,
                COMMIT,
                "14 timed",
            ),
            (
                file(&[native, result("a", "native", 3, &[1.0; 15])]),
                RID,
                COMMIT,
                "not `managed`",
            ),
            ("{}".to_owned(), RID, COMMIT, "no `results`"),
        ] {
            let problem = pages(&text, rid, commit).unwrap_err();
            assert!(problem.contains(expected), "{problem}");
        }
        assert!(pages("no JSON", RID, COMMIT).is_err());
    }

    #[test]
    fn parity_passes_only_with_every_page_of_the_same_commit_and_rid() {
        assert_eq!(
            parity_problem(&report(RID, COMMIT, &[true, true]), RID, COMMIT),
            None
        );
        for (text, expected) in [
            (report(RID, COMMIT, &[true, false]), "1 of 2 pages failed"),
            (report(RID, COMMIT, &[]), "no page"),
            (report("win-x64", COMMIT, &[true]), "`win-x64`"),
            (report(RID, "fff", &[true]), "`fff`"),
            ("{}".to_owned(), "`rid` is missing"),
        ] {
            let problem = parity_problem(&text, RID, COMMIT).unwrap();
            assert!(problem.contains(expected), "{problem}");
        }
    }

    #[test]
    fn the_decision_needs_the_speed_and_parity() {
        let page = |managed| {
            vec![Page {
                id: "render.1080p".to_owned(),
                managed,
                native: 1.0,
            }]
        };
        let fast = evaluate(page(1.6), None).unwrap();
        assert!(fast.enabled);
        assert!(describe(RID, &fast).ends_with("linux-x64: enabled"));

        assert!(!evaluate(page(1.4), None).unwrap().enabled);
        let failed = evaluate(page(1.6), Some("1 of 2 pages failed".to_owned())).unwrap();
        assert!(!failed.enabled);
        let text = describe(RID, &failed);
        assert!(text.contains("not passed: 1 of 2 pages failed"), "{text}");
        assert!(text.ends_with("linux-x64: disabled"), "{text}");
        assert!(evaluate(page(0.0), None).is_err());
    }

    #[test]
    fn another_rid_than_that_of_the_computer_is_refused() {
        let other = rids::ALL
            .iter()
            .find(|rid| rids::host().is_none_or(|host| host.rid != rid.rid))
            .unwrap();
        let failure = run(*other, None).unwrap_err();
        assert!(failure.message.contains("must run on a computer"));
    }
}
