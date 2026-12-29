//! `cargo xtask test --miri` (spec 26 TR-NAT-006, FR-NAT-004, T26.14.05): the tests of every crate with `unsafe` code under Miri,
//! which finds undefined behaviour that no processor shows: reads outside of a borrow, broken aliasing, races and bytes that were
//! never written. The kernels are the scalar ones, because `ps_simd::detect` finds no instruction set there.
//!
//! All tests take longer than a job of the workflow may, so each of its jobs runs a [`Part`] of the test files.

use std::collections::BTreeSet;
use std::path::Path;
use std::process::Command;
use std::str::FromStr;
use std::time::Instant;

use crate::source;
use crate::tool::{self, Failure, Outcome};
use crate::unsafe_report;

/// Pointers are never made from numbers. The tests read their files, so they are not isolated from the system.
const FLAGS: &str = "-Zmiri-strict-provenance -Zmiri-disable-isolation";

/// The crates with `unsafe` in their sources.
const CRATES: [&str; 4] = ["powersharp-render", "ps-compose", "ps-raster", "ps-simd"];

/// What does not run, and why.
const SKIPPED: [(&str, &str); 1] = [(
    "ps-abi-tests",
    "its tests call the C harness, and Miri cannot run C; AddressSanitizer runs them (sanitize.rs)",
)];

/// The crates below `root` whose sources use `unsafe`.
fn crates_with_unsafe(root: &Path) -> Result<BTreeSet<String>, String> {
    let mut crates = BTreeSet::new();
    for path in source::core_sources(root)? {
        if !unsafe_report::uses(&source::read(&path)?).is_empty()
            && let Some(name) = source::shown(&path, root).split('/').nth(1)
        {
            crates.insert(name.to_owned());
        }
    }
    Ok(crates)
}

/// A message for each crate with `unsafe` that would not run.
fn missing(found: &BTreeSet<String>) -> Vec<String> {
    let is_known =
        |name: &str| CRATES.contains(&name) || SKIPPED.iter().any(|(skipped, _)| *skipped == name);
    found
        .iter()
        .filter(|name| !is_known(name))
        .map(|name| {
            format!("`{name}` has `unsafe` code and is not in the list of xtask/src/miri.rs")
        })
        .collect()
}

/// One of several shares of the tests, counted from 1.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Part {
    number: usize,
    count: usize,
}

impl Part {
    /// All tests.
    pub const ALL: Self = Self {
        number: 1,
        count: 1,
    };

    /// Each n-th entry, so that every entry is in one part.
    fn of<T>(self, entries: Vec<T>) -> Vec<T> {
        entries
            .into_iter()
            .skip(self.number - 1)
            .step_by(self.count)
            .collect()
    }
}

impl FromStr for Part {
    type Err = String;

    fn from_str(text: &str) -> Result<Self, String> {
        let numbers = text
            .split_once('/')
            .and_then(|(number, count)| Some((number.parse().ok()?, count.parse().ok()?)));
        match numbers {
            Some((number, count)) if number > 0 && number <= count => Ok(Self { number, count }),
            _ => Err(format!("--part needs a part like 2/8, not `{text}`")),
        }
    }
}

/// The unit tests of a crate, its examples in comments, and each file of `tests`: what cargo is told to test.
fn targets(root: &Path) -> Result<Vec<[String; 3]>, String> {
    let mut targets = Vec::new();
    for name in CRATES {
        targets.push([name, "--lib", ""].map(str::to_owned));
        targets.push([name, "--doc", ""].map(str::to_owned));
        let folder = root.join("crates").join(name).join("tests");
        let entries = std::fs::read_dir(&folder)
            .map_err(|error| format!("cannot read {}: {error}", folder.display()))?;
        let mut files = Vec::new();
        for entry in entries {
            let path = entry
                .map_err(|error| format!("cannot read {}: {error}", folder.display()))?
                .path();
            if path.extension().is_some_and(|extension| extension == "rs")
                && let Some(file) = path.file_stem()
            {
                files.push(file.to_string_lossy().into_owned());
            }
        }
        files.sort();
        targets.extend(
            files
                .into_iter()
                .map(|file| [name.to_owned(), "--test".to_owned(), file]),
        );
    }
    Ok(targets)
}

fn tests([name, kind, file]: &[String; 3]) -> Command {
    let mut command = tool::cargo();
    command.args(["miri", "test", "--locked", "--no-fail-fast", "-p", name]);
    command.arg(kind);
    if !file.is_empty() {
        command.arg(file);
    }
    command
        .env("MIRIFLAGS", FLAGS)
        .env("RUSTFLAGS", "--cap-lints=warn");
    command
}

/// Runs the tests.
///
/// # Errors
///
/// Returns a [`Failure`] when a crate with `unsafe` is not listed, and when Miri or a test fails. The other tests run too.
pub fn run(part: Part) -> Outcome {
    let root = tool::native_root();
    let found = crates_with_unsafe(&root).map_err(Failure::new)?;
    let missing = missing(&found);
    if !missing.is_empty() {
        return Err(Failure::new(missing.join("\n")));
    }
    for (name, reason) in SKIPPED {
        println!("xtask: skipped {name}: {reason}");
    }
    let mut failed = Vec::new();
    for target in part.of(targets(&root).map_err(Failure::new)?) {
        let name = target.join(" ").trim_end().to_owned();
        println!("xtask: {name}");
        let start = Instant::now();
        if tool::run(&mut tests(&target), "the tests under Miri").is_err() {
            failed.push(name.clone());
        }
        println!("xtask: {name} took {} s", start.elapsed().as_secs());
    }
    if failed.is_empty() {
        Ok(())
    } else {
        Err(Failure::new(format!(
            "Miri or a test failed: {}",
            failed.join(", ")
        )))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_crate_with_unsafe_code_runs() {
        let found = crates_with_unsafe(&tool::native_root()).unwrap();
        assert_eq!(missing(&found), Vec::<String>::new());
        let listed: BTreeSet<String> = CRATES.map(str::to_owned).into();
        assert!(
            listed.is_subset(&found),
            "a crate without `unsafe` is listed: {found:?}"
        );
    }

    #[test]
    fn a_crate_that_is_not_listed_is_a_problem() {
        let found = BTreeSet::from([
            "ps-raster".to_owned(),
            "ps-abi-tests".into(),
            "ps-new".into(),
        ]);
        let problems = missing(&found);
        assert_eq!(problems.len(), 1);
        assert!(problems[0].contains("`ps-new`"));
    }

    #[test]
    fn miri_checks_provenance() {
        let command = tests(&["ps-simd", "--test", "detect"].map(str::to_owned));
        let line = tool::display(&command);
        assert!(line.contains("miri test --locked"), "{line}");
        assert!(line.contains("-p ps-simd --test detect"), "{line}");
        let flags = command.get_envs().find(|(key, _)| *key == "MIRIFLAGS");
        let flags = flags
            .and_then(|(_, value)| value)
            .unwrap()
            .to_string_lossy();
        assert!(flags.contains("-Zmiri-strict-provenance"));
    }

    /// The jobs of the workflow have every test, and a release asks for each of them (TR-NAT-006).
    #[test]
    fn the_workflow_runs_every_part_and_a_release_needs_them() {
        let workflows = tool::native_root().join("../.github/workflows");
        let workflow = source::read(&workflows.join("native.yml")).unwrap();
        let gate = source::read(&workflows.join("_native-gate.yml")).unwrap();
        let required: Vec<&str> = gate
            .lines()
            .filter_map(|line| {
                line.trim()
                    .strip_prefix("native.yml miri (")?
                    .strip_suffix(')')
            })
            .collect();
        let count = required.len();
        assert!(count > 1);
        let all = targets(&tool::native_root()).unwrap();
        assert!(
            all.iter()
                .any(|[name, _, file]| name == "ps-raster" && file == "cells")
        );
        let mut run = BTreeSet::new();
        for (index, text) in required.iter().enumerate() {
            assert_eq!(*text, format!("{}/{count}", index + 1));
            assert!(
                workflow.contains(&format!("\n          - {text}\n")),
                "{text} is not in native.yml"
            );
            let part: Part = text.parse().unwrap();
            run.extend(part.of(all.clone()));
        }
        assert_eq!(run.len(), all.len());
    }
}
