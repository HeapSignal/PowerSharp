//! `cargo xtask test --miri` (spec 26 TR-NAT-006, FR-NAT-004, T26.14.05): the tests of every crate with `unsafe` code under Miri,
//! which finds undefined behaviour that no processor shows: reads outside of a borrow, broken aliasing, races and bytes that were
//! never written. The kernels are the scalar ones, because `ps_simd::detect` finds no instruction set there. The kernels for x86-64
//! run with `--avx512` ([`run_avx512`], T26.11.06): Miri interprets the instructions of every level, so the bytes of AVX-512 are
//! compared on every computer and not only on a runner that happens to have such a processor.
//!
//! Miri keeps the borrows and the accesses of everything that a process has, and starts one test after the other. So each test gets a
//! process of its own, whose memory goes back at its end, and a few of them run at the same time. All tests take longer than a job
//! of the workflow should, so each of its jobs runs a [`Part`] of them, divided by the time that they take.

use std::collections::BTreeSet;
use std::fmt;
use std::path::Path;
use std::process::Command;
use std::str::FromStr;
use std::sync::{Mutex, MutexGuard, PoisonError};
use std::thread;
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

/// The most processes at the same time, on a computer with as many processors. The largest takes 6 GB (`tile_parts`) and
/// no other more than 1.5 GB, so four of them fit into the 16 GB of a runner of GitHub.
const MOST_JOBS: usize = 4;

/// The seconds that the tests take that need much longer than the others: crate, file of `tests` and name. They are processor
/// time of an Apple M-series computer that also did other work; only their relation matters. A new test that is slow belongs here, or one part takes longer.
const SLOW: [(&str, &str, &str, u64); 50] = [
    (
        "ps-compose",
        "layers",
        "nested_groups_have_the_managed_pixels",
        1478,
    ),
    (
        "ps-compose",
        "dash_clip",
        "the_pixels_are_those_of_every_dash",
        1246,
    ),
    (
        "ps-compose",
        "soft_mask",
        "masks_have_the_managed_pixels",
        1246,
    ),
    (
        "ps-compose",
        "bands",
        "content_at_every_row_offset_is_the_same_on_one_and_on_four_threads",
        1034,
    ),
    (
        "powersharp-render",
        "threads_equivalence",
        "golden_pages_and_islands_are_the_same_for_every_number_of_threads",
        983,
    ),
    (
        "ps-compose",
        "effects_stack",
        "full_stacks_have_the_managed_pixels",
        795,
    ),
    (
        "ps-compose",
        "glyphs",
        "the_cache_does_not_change_a_pixel_of_the_scenes",
        776,
    ),
    (
        "ps-compose",
        "tile_parts",
        "a_part_of_a_large_tile_has_the_pixels_of_the_whole",
        617,
    ),
    ("ps-compose", "image_cmd", "every_image_is_bit_exact", 604),
    ("ps-raster", "hairline", "every_hairline_is_bit_exact", 590),
    (
        "ps-compose",
        "tiles",
        "large_layers_with_effects_are_the_same_on_one_three_and_eight_threads",
        564,
    ),
    (
        "ps-compose",
        "effects_stack",
        "reflections_have_the_managed_pixels",
        518,
    ),
    (
        "ps-compose",
        "operators",
        "every_operator_after_every_mode_has_the_managed_results",
        479,
    ),
    (
        "ps-compose",
        "effects_stack",
        "shadows_have_the_managed_pixels",
        469,
    ),
    (
        "ps-raster",
        "clip",
        "every_scene_is_bit_exact_after_each_push_and_pop",
        443,
    ),
    (
        "ps-compose",
        "dash_clip",
        "a_moved_path_has_the_dashes_of_its_new_place",
        436,
    ),
    (
        "ps-raster",
        "fill_rules",
        "every_random_polygon_is_bit_exact",
        257,
    ),
    (
        "powersharp-render",
        "limits",
        "a_display_list_above_the_budget_is_refused_before_it_is_copied",
        222,
    ),
    (
        "powersharp-render",
        "support",
        "a_scene_is_refused_before_anything_happens_exactly_when_it_uses_what_the_core_does_not_draw",
        218,
    ),
    (
        "powersharp-render",
        "limits",
        "layers_are_accounted_while_they_live_and_returned_when_dropped",
        217,
    ),
    (
        "ps-compose",
        "bands",
        "the_refusal_of_memory_does_not_depend_on_the_threads",
        217,
    ),
    (
        "ps-compose",
        "effects_stack",
        "a_fill_overlay_of_each_mode_has_the_managed_pixels",
        198,
    ),
    (
        "ps-compose",
        "effects_blur",
        "glows_have_the_managed_pixels",
        182,
    ),
    (
        "ps-compose",
        "effects_blur",
        "blurs_have_the_managed_pixels",
        171,
    ),
    (
        "ps-compose",
        "glyphs",
        "masks_of_other_pages_do_not_change_a_pixel",
        80,
    ),
    (
        "powersharp-render",
        "callbacks",
        "an_island_needs_the_images_of_its_layer_and_with_the_backdrop_those_before_it",
        151,
    ),
    (
        "ps-compose",
        "pool",
        "every_number_is_done_once_and_the_result_is_that_of_one_thread",
        110,
    ),
    (
        "powersharp-render",
        "callbacks",
        "masks_and_fill_overlays_of_layers_are_walked",
        105,
    ),
    (
        "powersharp-render",
        "support",
        "a_radius_that_a_limit_cuts_is_reported",
        102,
    ),
    (
        "ps-compose",
        "effects_stack",
        "effects_with_extreme_parameters_have_the_managed_pixels",
        85,
    ),
    (
        "ps-compose",
        "image_cmd",
        "an_override_replaces_the_mode_of_the_command",
        81,
    ),
    (
        "ps-compose",
        "blend",
        "every_mode_has_the_managed_results",
        80,
    ),
    (
        "powersharp-render",
        "callbacks",
        "a_destination_is_measured_in_device_pixels_and_capped_by_the_image",
        63,
    ),
    (
        "powersharp-render",
        "handles",
        "create_and_destroy_in_a_loop_returns_the_allocator_to_zero",
        63,
    ),
    (
        "powersharp-render",
        "callbacks",
        "a_translucent_vector_image_is_a_layer_and_one_with_effects_is_requested",
        61,
    ),
    (
        "powersharp-render",
        "support",
        "the_table_has_every_feature_once_and_the_scenes_use_them",
        56,
    ),
    (
        "powersharp-render",
        "glyph_outlines",
        "outlines_that_do_not_fit_clear_the_cache_between_pages",
        50,
    ),
    (
        "powersharp-render",
        "callbacks",
        "image_paints_and_pattern_tiles_are_requested_at_their_device_size",
        48,
    ),
    (
        "powersharp-render",
        "callbacks",
        "callbacks_and_parameters_are_validated",
        47,
    ),
    (
        "powersharp-render",
        "callbacks",
        "sub_lists_that_double_the_work_at_each_level_are_refused_quickly",
        45,
    ),
    (
        "ps-compose",
        "pool",
        "threads_that_cannot_be_started_change_nothing_but_the_time",
        39,
    ),
    (
        "powersharp-render",
        "cancel",
        "a_flag_set_by_another_thread_ends_the_call_within_10_ms",
        38,
    ),
    (
        "ps-raster",
        "span",
        "a_shader_gives_each_pixel_of_a_span_its_color",
        37,
    ),
    (
        "powersharp-render",
        "callbacks",
        "layers_beyond_the_limits_are_unsupported_before_any_callback",
        32,
    ),
    (
        "ps-raster",
        "cells",
        "a_full_buffer_with_a_table_has_the_sums_of_every_addition",
        32,
    ),
    (
        "powersharp-render",
        "limits",
        "a_refusing_allocator_gives_out_of_memory_for_a_display_list",
        31,
    ),
    (
        "powersharp-render",
        "handles",
        "ten_thousand_contexts_and_lists_return_the_allocator_to_zero",
        30,
    ),
    (
        "ps-compose",
        "effects_blur",
        "soft_edges_have_the_managed_pixels",
        26,
    ),
    (
        "ps-compose",
        "layers",
        "a_layer_outside_the_page_changes_nothing_and_leaves_the_state_as_it_was",
        24,
    ),
    (
        "powersharp-render",
        "limits",
        "a_refusing_allocator_gives_out_of_memory_for_a_layer",
        20,
    ),
];

/// The seconds of every other test, most of which are the start of Miri.
const OTHERS: u64 = 3;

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

    /// The tests of this part, those that take longest first. Each goes to the part that has the least to do so far, so every test is
    /// in one part, and the parts take about the same time.
    fn of(self, mut tests: Vec<Test>) -> Vec<Test> {
        tests.sort_by(|a, b| b.seconds().cmp(&a.seconds()).then_with(|| a.cmp(b)));
        let mut seconds = vec![0; self.count];
        tests.retain(|test| {
            let least = (0..self.count).min_by_key(|&part| seconds.get(part).copied());
            let part = least.unwrap_or_default();
            if let Some(sum) = seconds.get_mut(part) {
                *sum += test.seconds();
            }
            part + 1 == self.number
        });
        tests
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

/// What one process runs: a test, or the examples in the comments of a crate, which cargo gives processes of their own.
#[derive(Debug, Clone, PartialEq, Eq, PartialOrd, Ord)]
struct Test {
    target: [String; 3],
    name: String,
}

impl Test {
    fn seconds(&self) -> u64 {
        let [package, _, file] = &self.target;
        SLOW.iter()
            .find(|slow| (slow.0, slow.1, slow.2) == (package, file, &self.name))
            .map_or(OTHERS, |slow| slow.3)
    }

    fn command(&self) -> Command {
        let mut command = cargo(&self.target);
        if !self.name.is_empty() {
            command.args(["--", "--exact", &self.name]);
        }
        command
    }

    /// Whether the output is that of a test that ran. A name that is not found is no failure for the test program.
    fn has_run(&self, output: &str) -> bool {
        self.name.is_empty()
            || output.contains("test result: ok. 1 passed; 0 failed; 0 ignored;")
            || output.contains("test result: ok. 0 passed; 0 failed; 1 ignored;")
    }
}

impl fmt::Display for Test {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        let [package, kind, file] = &self.target;
        write!(f, "{package} {kind}")?;
        for part in [file, &self.name] {
            if !part.is_empty() {
                write!(f, " {part}")?;
            }
        }
        Ok(())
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

fn cargo([name, kind, file]: &[String; 3]) -> Command {
    let mut command = miri();
    command.args(["-p", name, kind]);
    if !file.is_empty() {
        command.arg(file);
    }
    command
}

fn miri() -> Command {
    let mut command = tool::cargo();
    command
        .args(["miri", "test", "--locked"])
        .env("MIRIFLAGS", FLAGS)
        .env("RUSTFLAGS", "--cap-lints=warn");
    command
}

/// The names in the output of a test program that lists its tests.
fn names(list: &str) -> impl Iterator<Item = &str> {
    list.lines().filter_map(|line| line.strip_suffix(": test"))
}

/// Every test there is under Miri. The test programs are asked, because some tests are for one kind of processor.
fn all_tests(root: &Path) -> Result<Vec<Test>, Failure> {
    let mut build = miri();
    build.arg("--no-run");
    build.args(CRATES.iter().flat_map(|name| ["-p", name]));
    tool::run(&mut build, "the build for Miri")?;
    let mut tests = Vec::new();
    for target in targets(root).map_err(Failure::new)? {
        let mut found = vec![String::new()];
        if target[1] != "--doc" {
            let mut list = cargo(&target);
            list.args(["--", "--list"]);
            let list = tool::capture(&mut list, "the list of tests under Miri")?;
            found = names(&list).map(str::to_owned).collect();
        }
        tests.extend(found.into_iter().map(|name| Test {
            target: target.clone(),
            name,
        }));
    }
    Ok(tests)
}

/// Runs a test and shows its output when it failed. The output of tests that run at the same time is not mixed.
fn passes(test: &Test) -> bool {
    println!("xtask: {test}");
    let start = Instant::now();
    let mut command = test.command();
    let (has_passed, text) = match command.output() {
        Ok(output) => {
            let text = [output.stdout, output.stderr].concat();
            let text = String::from_utf8_lossy(&text).into_owned();
            (output.status.success() && test.has_run(&text), text)
        }
        Err(error) => (false, format!("error: {error}")),
    };
    let seconds = start.elapsed().as_secs();
    if has_passed {
        println!("xtask: {test} took {seconds} s");
    } else {
        let line = tool::display(&command);
        println!("xtask: {test} failed after {seconds} s: {line}\n{text}");
    }
    has_passed
}

/// Runs the tests, `jobs` at the same time or as many as there are processors, up to [`MOST_JOBS`].
///
/// # Errors
///
/// Returns a [`Failure`] when a crate with `unsafe` is not listed, and when Miri or a test fails. The other tests run too.
pub fn run(part: Part, jobs: Option<usize>) -> Outcome {
    let root = tool::native_root();
    let found = crates_with_unsafe(&root).map_err(Failure::new)?;
    let missing = missing(&found);
    if !missing.is_empty() {
        return Err(Failure::new(missing.join("\n")));
    }
    for (name, reason) in SKIPPED {
        println!("xtask: skipped {name}: {reason}");
    }
    let start = Instant::now();
    let all = all_tests(&root)?;
    let count = all.len();
    let tests = part.of(all);
    let jobs = jobs.unwrap_or_else(|| {
        let processors = thread::available_parallelism().map_or(1, usize::from);
        processors.min(MOST_JOBS)
    });
    println!(
        "xtask: {} of {count} tests, {jobs} at the same time",
        tests.len()
    );
    let (queue, failed) = (Mutex::new(tests.iter()), Mutex::new(Vec::new()));
    thread::scope(|scope| {
        for _ in 0..jobs {
            scope.spawn(|| {
                loop {
                    let next = lock(&queue).next();
                    let Some(test) = next else { break };
                    if !passes(test) {
                        lock(&failed).push(test.to_string());
                    }
                }
            });
        }
    });
    println!("xtask: Miri took {} s", start.elapsed().as_secs());
    let failed = lock(&failed);
    if failed.is_empty() {
        Ok(())
    } else {
        Err(Failure::new(format!(
            "Miri or a test failed: {}",
            failed.join(", ")
        )))
    }
}

/// The comparisons of the kernels for x86-64 with the scalar ones.
fn avx512() -> Command {
    let mut command = tool::cargo();
    command
        .args(["miri", "test", "--locked"])
        .args(["--target", "x86_64-unknown-linux-gnu"])
        .args(["--target-dir", "target/miri-avx512"])
        .args(["-p", "ps-simd"])
        .args(["--test", "x86_composite", "--test", "x86_paint"])
        .env("MIRIFLAGS", FLAGS)
        // `ps_simd::detect` finds the instruction sets under Miri only in a build that takes them for granted.
        .env(
            "RUSTFLAGS",
            "--cap-lints=warn -Ctarget-feature=+avx512f,+avx512bw,+avx512vl",
        );
    command
}

/// Runs the kernels for SSE4.1, AVX2 and AVX-512 under Miri and compares them with the scalar ones, with some of the lengths and
/// values of the tests on a processor.
///
/// # Errors
///
/// Returns a [`Failure`] when Miri or a test fails.
pub fn run_avx512() -> Outcome {
    tool::run(&mut avx512(), "the kernels for x86-64 under Miri")
}

fn lock<T>(mutex: &Mutex<T>) -> MutexGuard<'_, T> {
    mutex.lock().unwrap_or_else(PoisonError::into_inner)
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

    fn test(package: &str, file: &str, name: &str) -> Test {
        Test {
            target: [package, "--test", file].map(str::to_owned),
            name: name.to_owned(),
        }
    }

    /// The tests by the sources: a function after `#[test]`, and the examples of each crate. Those of modules have a longer name for
    /// the test program.
    fn tests_of_the_sources() -> Vec<Test> {
        let root = tool::native_root();
        let mut tests = Vec::new();
        for target in targets(&root).unwrap() {
            let [package, kind, file] = &target;
            let folder = root.join("crates").join(package);
            let files = match kind.as_str() {
                "--test" => vec![folder.join("tests").join(format!("{file}.rs"))],
                "--lib" => source::core_sources(&root)
                    .unwrap()
                    .into_iter()
                    .filter(|path| path.starts_with(&folder))
                    .collect(),
                _ => {
                    tests.push(test_of(&target, ""));
                    continue;
                }
            };
            for path in files {
                let code = source::code_only(&source::read(&path).unwrap());
                let of_file = code.split("#[test]").skip(1).map(|code| {
                    let (_, code) = code.split_once("fn ").unwrap();
                    test_of(&target, code.split('(').next().unwrap())
                });
                tests.extend(of_file);
            }
        }
        tests
    }

    fn test_of(target: &[String; 3], name: &str) -> Test {
        Test {
            target: target.clone(),
            name: name.to_owned(),
        }
    }

    #[test]
    fn miri_checks_provenance_and_runs_one_test() {
        let command = test("ps-simd", "detect", "a_name").command();
        let line = tool::display(&command);
        assert!(line.contains("miri test --locked"), "{line}");
        let end = "-p ps-simd --test detect -- --exact a_name";
        assert!(line.ends_with(end), "{line}");
        let flags = command.get_envs().find(|(key, _)| *key == "MIRIFLAGS");
        let flags = flags
            .and_then(|(_, value)| value)
            .unwrap()
            .to_string_lossy();
        assert!(flags.contains("-Zmiri-strict-provenance"));
        let doc = test_of(&["ps-simd", "--doc", ""].map(str::to_owned), "");
        assert!(tool::display(&doc.command()).ends_with("-p ps-simd --doc"));
    }

    #[test]
    fn the_avx512_kernels_run_in_a_build_that_has_them() {
        let command = avx512();
        let line = tool::display(&command);
        assert!(line.contains("--target x86_64-unknown-linux-gnu"), "{line}");
        let flags = command.get_envs().find(|(key, _)| *key == "RUSTFLAGS");
        let flags = flags.and_then(|(_, value)| value).unwrap();
        for feature in ["+avx512f", "+avx512bw", "+avx512vl"] {
            assert!(flags.to_string_lossy().contains(feature), "{feature}");
        }
        let workflows = tool::native_root().join("../.github/workflows");
        let workflow = source::read(&workflows.join("native.yml")).unwrap();
        assert!(workflow.contains("cargo xtask test --miri --avx512"));
    }

    #[test]
    fn a_test_that_did_not_run_has_not_passed() {
        let one = test("ps-simd", "detect", "a_name");
        let result = |numbers: &str| {
            one.has_run(&format!(
                "test result: ok. {numbers}; 0 measured; 3 filtered out"
            ))
        };
        assert!(result("1 passed; 0 failed; 0 ignored"));
        assert!(result("0 passed; 0 failed; 1 ignored"));
        assert!(!result("0 passed; 0 failed; 0 ignored"));
        assert!(!one.has_run(""));
    }

    #[test]
    fn the_names_are_those_of_the_list() {
        let list = "a_name: test\nof::a_module: test\n\n2 tests, 0 benchmarks\n";
        assert_eq!(names(list).collect::<Vec<_>>(), ["a_name", "of::a_module"]);
    }

    /// A test that was renamed or taken away would leave its time behind.
    #[test]
    fn every_slow_test_is_there_once() {
        let tests = tests_of_the_sources();
        for (index, (package, file, name, seconds)) in SLOW.into_iter().enumerate() {
            assert!(tests.contains(&test(package, file, name)), "{file} {name}");
            assert!(seconds > OTHERS, "{file} {name}");
            let key =
                |slow: &(&'static str, &'static str, &'static str, u64)| (slow.0, slow.1, slow.2);
            let first = SLOW
                .iter()
                .position(|slow| key(slow) == (package, file, name));
            assert_eq!(first, Some(index), "{file} {name}");
        }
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
        let mut all = tests_of_the_sources();
        assert!(all.len() > 200, "{}", all.len());
        assert!(all.contains(&test(
            "ps-raster",
            "cells",
            "an_edge_of_a_million_rows_is_exact"
        )));
        let (mut run, mut seconds) = (Vec::new(), Vec::new());
        for (index, text) in required.iter().enumerate() {
            assert_eq!(*text, format!("{}/{count}", index + 1));
            assert!(
                workflow.contains(&format!("\n          - {text}\n")),
                "{text} is not in native.yml"
            );
            let part = text.parse::<Part>().unwrap().of(all.clone());
            seconds.push(part.iter().map(Test::seconds).sum::<u64>());
            run.extend(part);
        }
        run.sort();
        all.sort();
        assert_eq!(run, all, "each test is in one part");
        let (least, most) = (seconds.iter().min().unwrap(), seconds.iter().max().unwrap());
        assert!(most * 4 <= least * 5, "the parts take {seconds:?} s");
    }
}
