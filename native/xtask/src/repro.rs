//! `cargo xtask repro-check --rid <rid>` (spec 26 FR-NAT-213, TR-NAT-007).
//!
//! It copies `native/` and the files outside of it that a build reads to two folders whose paths have different lengths, builds the library in each with a target folder and a
//! `CARGO_HOME` of its own through `cargo xtask build`, and compares every file of the two outputs. `cargo xtask build` sets the rest: the
//! path remaps, `--locked`, the time of the sources and the deterministic archives.

use std::collections::BTreeSet;
use std::path::{Path, PathBuf};

use crate::apple;
use crate::pdb;
use crate::rids::Rid;
use crate::sha256;
use crate::tool::{self, Failure, Outcome};

/// The folders of the two builds. Paths of the same length could hide a path that got into a file only as an offset.
const FOLDERS: [&str; 2] = ["a", "second-build-in-a-longer-path"];

/// The most streams of a PDB that a report names. An annotation of GitHub holds about 4,000 characters.
const STREAMS: usize = 12;

/// The files outside of `native/` that a build reads, from `native/`.
const OUTSIDE: [&str; 1] = [apple::TARGETS];

/// Folders of `native/` that a build writes and does not read.
const SKIPPED: [&str; 2] = ["target", ".git"];

fn failed(what: &str, path: &Path, error: &std::io::Error) -> Failure {
    Failure::new(format!("cannot {what} {}: {error}", path.display()))
}

/// Copies a folder without [`SKIPPED`].
fn copy(from: &Path, to: &Path) -> Outcome {
    std::fs::create_dir_all(to).map_err(|error| failed("create", to, &error))?;
    for entry in std::fs::read_dir(from).map_err(|error| failed("read", from, &error))? {
        let entry = entry.map_err(|error| failed("read", from, &error))?;
        let (source, target) = (entry.path(), to.join(entry.file_name()));
        if source.is_dir() {
            if !SKIPPED.iter().any(|name| entry.file_name() == *name) {
                copy(&source, &target)?;
            }
        } else {
            std::fs::copy(&source, &target).map_err(|error| failed("copy", &source, &error))?;
        }
    }
    Ok(())
}

/// The names of all files below `folder`, relative to it and with `/`.
fn files(folder: &Path) -> Result<BTreeSet<String>, Failure> {
    let mut found = BTreeSet::new();
    let mut open = vec![(folder.to_path_buf(), String::new())];
    while let Some((path, prefix)) = open.pop() {
        for entry in std::fs::read_dir(&path).map_err(|error| failed("read", &path, &error))? {
            let entry = entry.map_err(|error| failed("read", &path, &error))?;
            let name = format!("{prefix}{}", entry.file_name().to_string_lossy());
            if entry.path().is_dir() {
                open.push((entry.path(), format!("{name}/")));
            } else {
                found.insert(name);
            }
        }
    }
    Ok(found)
}

/// The bytes around a place as text, so that a path or a name shows itself; a byte that is no printable character is a dot.
fn around(bytes: &[u8], offset: usize) -> String {
    let start = offset.saturating_sub(40);
    bytes
        .iter()
        .skip(start)
        .take(offset - start + 40)
        .map(|&byte| {
            if byte == b' ' || byte.is_ascii_graphic() {
                char::from(byte)
            } else {
                '.'
            }
        })
        .collect()
}

/// What differs between two files, or `None`.
fn difference(first: &[u8], second: &[u8]) -> Option<String> {
    if first == second {
        return None;
    }
    let offset = first.iter().zip(second).take_while(|(a, b)| a == b).count();
    Some(format!(
        "the first different byte is at offset {offset} ({offset:#x}); {} bytes with SHA-256 {}, and {} bytes with SHA-256 {}; around it \"{}\" and \"{}\"",
        first.len(),
        sha256::hex(first),
        second.len(),
        sha256::hex(second),
        around(first, offset),
        around(second, offset)
    ))
}

/// Compares every file of two outputs. Returns a line for each equal file, or the failure that names every difference.
fn compare(first: &Path, second: &Path) -> Result<Vec<String>, Failure> {
    let (left, right) = (files(first)?, files(second)?);
    if left.is_empty() && right.is_empty() {
        return Err(Failure::new("the builds wrote no file"));
    }
    let read = |folder: &Path, name: &str| {
        let path = folder.join(name);
        std::fs::read(&path).map_err(|error| failed("read", &path, &error))
    };
    let (mut equal, mut problems) = (Vec::new(), Vec::new());
    for name in left.union(&right) {
        if !left.contains(name) || !right.contains(name) {
            let build = if left.contains(name) {
                "first"
            } else {
                "second"
            };
            problems.push(format!("{name}: only the {build} build wrote it"));
            continue;
        }
        let (bytes, other) = (read(first, name)?, read(second, name)?);
        match difference(&bytes, &other) {
            Some(difference) => {
                problems.push(format!("{name}: {difference}"));
                // The place in the file says little about a PDB.
                let streams = name
                    .ends_with(".pdb")
                    .then(|| pdb::different_streams(&bytes, &other))
                    .flatten();
                let streams = streams.unwrap_or_default();
                problems.extend(
                    streams
                        .iter()
                        .take(STREAMS)
                        .map(|stream| format!("{name}: {stream}")),
                );
            }
            None => equal.push(format!("{}  {name}", sha256::hex(&bytes))),
        }
    }
    if problems.is_empty() {
        Ok(equal)
    } else {
        Err(Failure::new(format!(
            "the two builds differ:\n{}",
            problems
                .iter()
                // eng/ci/annotate.sh shows the lines that begin like this outside of the log too.
                .map(|problem| format!("error: {problem}"))
                .collect::<Vec<_>>()
                .join("\n")
        )))
    }
}

/// The `CARGO_HOME` of this process.
fn cargo_home() -> Option<PathBuf> {
    std::env::var_os("CARGO_HOME")
        .map(PathBuf::from)
        .or_else(|| {
            std::env::var_os("HOME")
                .or_else(|| std::env::var_os("USERPROFILE"))
                .map(|home| Path::new(&home).join(".cargo"))
        })
}

/// Copies the sources to `folder`, builds `rid` there and returns the folder of the output.
fn build(rid: &Rid, folder: &Path) -> Result<PathBuf, Failure> {
    let (sources, home, out) = (
        folder.join("native"),
        folder.join("cargo"),
        folder.join("out"),
    );
    copy(&tool::native_root(), &sources)?;
    for file in OUTSIDE {
        tool::copy(&tool::native_root().join(file), &sources.join(file))?;
    }
    std::fs::create_dir_all(&home).map_err(|error| failed("create", &home, &error))?;
    // The packed crates, whose checksums Cargo.lock has, are taken along, so nothing is downloaded a second time.
    for part in ["registry/index", "registry/cache"] {
        if let Some(from) = cargo_home()
            .map(|home| home.join(part))
            .filter(|path| path.is_dir())
        {
            copy(&from, &home.join(part))?;
        }
    }
    let mut cargo = tool::cargo();
    cargo
        .current_dir(&sources)
        .args(["run", "--locked", "--package", "xtask", "--"])
        .args(["build", "--rid", rid.rid, "--out"])
        .arg(&out)
        .env("CARGO_HOME", &home)
        // Below the sources, as in a normal build: the linker of Apple computes LC_UUID from the paths of the object files, and only
        // those below the workspace become relative (`rust_flags`).
        .env("CARGO_TARGET_DIR", sources.join("target"));
    // The copy is no Git repository, so it cannot ask for the time of the commit.
    if let Some(time) = tool::source_time() {
        cargo.env("SOURCE_DATE_EPOCH", time.to_string());
    }
    tool::run(&mut cargo, &format!("the build in {}", folder.display()))?;
    Ok(out.join(rid.rid))
}

/// Builds the library of `rid` twice and compares the files.
///
/// # Errors
///
/// Returns a [`Failure`] when a build fails or a file differs; the two builds are kept then.
pub fn run(rid: Rid) -> Outcome {
    let work = tool::read_metadata()?
        .target_directory
        .join("repro")
        .join(rid.rid);
    if work.is_dir() {
        std::fs::remove_dir_all(&work).map_err(|error| failed("remove", &work, &error))?;
    }
    let [first, second] = FOLDERS.map(|name| work.join(name));
    let (first, second) = (build(&rid, &first)?, build(&rid, &second)?);
    for line in compare(&first, &second)? {
        println!("xtask: {line}");
    }
    println!("xtask: both builds of {} are the same", rid.rid);
    std::fs::remove_dir_all(&work).map_err(|error| failed("remove", &work, &error))
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Two folders below the system's folder for temporary files, which are removed at the end.
    struct Outputs(PathBuf);

    impl Outputs {
        fn new(test: &str) -> Self {
            let root =
                std::env::temp_dir().join(format!("xtask-repro-{test}-{}", std::process::id()));
            for name in FOLDERS {
                std::fs::create_dir_all(root.join(name).join("symbols")).unwrap();
            }
            Self(root)
        }

        fn write(&self, folder: usize, name: &str, bytes: &[u8]) {
            std::fs::write(self.0.join(FOLDERS[folder]).join(name), bytes).unwrap();
        }

        fn compare(&self) -> Result<Vec<String>, Failure> {
            let [first, second] = FOLDERS.map(|name| self.0.join(name));
            compare(&first, &second)
        }
    }

    impl Drop for Outputs {
        fn drop(&mut self) {
            let _ = std::fs::remove_dir_all(&self.0);
        }
    }

    #[test]
    fn equal_outputs_are_listed_with_their_hashes() {
        let outputs = Outputs::new("equal");
        for folder in 0..2 {
            outputs.write(folder, "lib.so", b"abc");
            outputs.write(folder, "symbols/lib.so.debug", b"");
        }

        assert_eq!(
            outputs.compare().unwrap(),
            [
                "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  lib.so",
                "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855  symbols/lib.so.debug",
            ]
        );
    }

    #[test]
    fn a_difference_names_the_file_and_the_first_byte() {
        let outputs = Outputs::new("different");
        outputs.write(0, "lib.so", b"0123456789abcdefgh");
        outputs.write(1, "lib.so", b"0123456789abcdefgH");
        outputs.write(0, "same", b"x");
        outputs.write(1, "same", b"x");

        let message = outputs.compare().unwrap_err().message;

        assert!(
            message.contains("lib.so: the first different byte is at offset 17 (0x11)"),
            "{message}"
        );
        assert!(!message.contains("same"), "{message}");
    }

    #[test]
    fn a_longer_file_differs_at_the_end_of_the_shorter_one() {
        let text = difference(b"abc", b"abcd").unwrap();

        assert!(text.contains("offset 3 (0x3); 3 bytes"), "{text}");
        assert!(text.contains("and 4 bytes"), "{text}");
        assert_eq!(difference(b"abc", b"abc"), None);
    }

    #[test]
    fn a_file_of_one_build_alone_and_an_empty_output_fail() {
        let outputs = Outputs::new("missing");
        assert!(outputs.compare().unwrap_err().message.contains("no file"));

        outputs.write(1, "symbols/lib.pdb", b"x");

        let message = outputs.compare().unwrap_err().message;
        assert!(
            message.contains("symbols/lib.pdb: only the second build wrote it"),
            "{message}"
        );
    }

    #[test]
    fn the_copy_leaves_out_what_builds_write() {
        let outputs = Outputs::new("copy");
        std::fs::create_dir_all(outputs.0.join("a/target")).unwrap();
        outputs.write(0, "target/big", b"x");
        outputs.write(0, "symbols/kept", b"x");

        let copied = outputs.0.join("copied");
        copy(&outputs.0.join("a"), &copied).unwrap();

        assert_eq!(
            files(&copied).unwrap(),
            BTreeSet::from(["symbols/kept".to_owned()])
        );
    }
}
