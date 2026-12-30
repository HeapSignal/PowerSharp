//! `cargo xtask pack --artifacts <dir> --out <dir>` (spec 26 FR-NAT-006, FR-NAT-214, T26.16.02).
//!
//! Puts together what the package PowerSharp.Rendering.Native has besides its binding: the libraries that `cargo xtask build` wrote to
//! `<artifacts>/<rid>/`, the notices and the SBOM. `dotnet pack -p:PowerSharpNativeAssets=<out>` takes the folder as it is.
//!
//! - `<out>/runtimes/<rid>/native/<library>` without the symbol files, which are published on their own (FR-NAT-215): with `--symbols` they are
//!   put into `<symbols>/<rid>-<build ID>/`;
//! - `<out>/THIRD-PARTY-NOTICES.txt`, which `cargo about` generates again: the command fails when the committed file is another one;
//! - `<out>/native.spdx.json` (`sbom.rs`).
//!
//! The table of the gate (spec 26 section 4.7) is no file: it is compiled into the binding (D-198).

use std::path::{Path, PathBuf};
use std::process::Command;

use crate::deps;
use crate::json;
use crate::rids::{self, Rid};
use crate::sbom;
use crate::size;
use crate::source;
use crate::symbols;
use crate::tool::{self, Failure, Outcome};

/// The notices in `native/` and in the package.
const NOTICES: &str = "THIRD-PARTY-NOTICES.txt";

/// The SBOM in the package.
const SBOM: &str = "native.spdx.json";

/// The arguments that generate the notices, without the file that they are written to.
const ABOUT: [&str; 8] = [
    "about",
    "generate",
    "--manifest-path",
    "crates/powersharp-render/Cargo.toml",
    "--locked",
    "--fail",
    "--config",
    "about.toml",
];

/// Generates the notices to `file`.
fn about(file: &Path) -> Command {
    let mut cargo = tool::cargo();
    cargo
        .args(ABOUT)
        .arg("--output-file")
        .arg(file)
        .arg("about.hbs");
    cargo
}

/// The RIDs with a library below `artifacts`.
fn built(artifacts: &Path) -> Vec<(Rid, PathBuf)> {
    rids::ALL
        .iter()
        .map(|rid| (*rid, artifacts.join(rid.rid).join(rid.artifact)))
        .filter(|(_, library)| library.is_file())
        .collect()
}

fn failed(what: &Path, error: &std::io::Error) -> Failure {
    Failure::new(format!("{}: {error}", what.display()))
}

/// What in `artifacts` cannot go into a package (T26.16.04): a folder that is no RID or has no library, a library whose symbols are lost or belong to
/// another build, a file that no build writes, and, unless the package is `partial`, a RID of a release that is not there.
fn problems(artifacts: &Path, partial: bool) -> Result<Vec<String>, Failure> {
    let mut problems = Vec::new();
    for entry in std::fs::read_dir(artifacts).map_err(|error| failed(artifacts, &error))? {
        let entry = entry.map_err(|error| failed(artifacts, &error))?;
        let name = entry.file_name().to_string_lossy().into_owned();
        match rids::find(&name) {
            Some(rid) if entry.path().join(rid.artifact).is_file() => {
                let symbols = symbols::file_of(&rid);
                if let Some(symbols) = &symbols {
                    let path = entry.path().join(symbols);
                    if !path.exists() {
                        problems.push(format!("{name}: the symbol file {symbols} is missing"));
                    } else if let Err(problem) = symbols::check(&rid, &entry.path(), &path) {
                        problems.push(problem);
                    }
                }
                for file in
                    std::fs::read_dir(entry.path()).map_err(|error| failed(artifacts, &error))?
                {
                    let file = file.map_err(|error| failed(artifacts, &error))?.file_name();
                    let file = file.to_string_lossy();
                    let is_known = [rid.artifact, size::REPORT].contains(&file.as_ref())
                        || symbols.as_deref() == Some(file.as_ref());
                    if !is_known {
                        problems.push(format!("{name}: no build writes the file {file}"));
                    }
                }
            }
            Some(rid) => problems.push(format!("{name}: the library {} is missing", rid.artifact)),
            None => problems.push(format!("{name}: this is no RID of spec 26 section 6.5")),
        }
    }
    if !partial {
        let missing = rids::ALL
            .iter()
            .filter(|rid| !rid.is_best_effort() && !artifacts.join(rid.rid).exists());
        problems.extend(missing.map(|rid| format!("{}: a release needs this library", rid.rid)));
    }
    problems.sort();
    Ok(problems)
}

/// Copies the libraries of `artifacts` to `out` and returns their RIDs.
fn stage(
    artifacts: &Path,
    out: &Path,
    symbols: Option<&Path>,
    partial: bool,
) -> Result<Vec<&'static str>, Failure> {
    let built = built(artifacts);
    if built.is_empty() {
        return Err(Failure::new(format!(
            "no library in {}; `cargo xtask build --rid <rid> --out <dir>` writes them",
            artifacts.display()
        )));
    }
    let problems = problems(artifacts, partial)?;
    if !problems.is_empty() {
        return Err(Failure::new(format!(
            "{} cannot be packed:\n{}",
            artifacts.display(),
            problems.join("\n")
        )));
    }
    for (rid, library) in &built {
        tool::copy(
            library,
            &out.join("runtimes")
                .join(rid.rid)
                .join("native")
                .join(rid.artifact),
        )?;
        if let (Some(folder), Some(name)) = (symbols, symbols::file_of(rid)) {
            let from = artifacts.join(rid.rid);
            let id = symbols::check(rid, &from, &from.join(&name)).map_err(Failure::new)?;
            tool::copy(
                &from.join(&name),
                &folder.join(format!("{}-{id}", rid.rid)).join(&name),
            )?;
        }
    }
    Ok(built.iter().map(|(rid, _)| rid.rid).collect())
}

/// Compares the generated notices with the committed ones.
fn compare_notices(generated: &str, committed: &str) -> Result<(), String> {
    // Git may have changed the line ends of the committed file on Windows.
    if generated.replace("\r\n", "\n") == committed.replace("\r\n", "\n") {
        return Ok(());
    }
    Err(format!(
        "native/{NOTICES} does not have the crates of the locked graph (FR-NAT-214); in native/, run `cargo {} --output-file {NOTICES} about.hbs` and commit the file",
        ABOUT.join(" ")
    ))
}

/// Stages the files of the package.
///
/// # Errors
///
/// Returns a [`Failure`] when there is no library, `out` has files already, the notices are stale or a file cannot be written.
pub fn run(artifacts: &Path, out: &Path, symbols: Option<&Path>, partial: bool) -> Outcome {
    let current = std::env::current_dir()
        .map_err(|error| Failure::new(format!("the current directory: {error}")))?;
    let (artifacts, out) = (current.join(artifacts), current.join(out));
    // A file of an earlier run would get into the package.
    if std::fs::read_dir(&out).is_ok_and(|mut entries| entries.next().is_some()) {
        return Err(Failure::new(format!("{} is not empty", out.display())));
    }
    let symbols = symbols.map(|folder| current.join(folder));
    let rids = stage(&artifacts, &out, symbols.as_deref(), partial)?;

    let root = tool::native_root();
    let notices = out.join(NOTICES);
    tool::run(
        &mut about(&notices),
        "cargo about (install it with `cargo install cargo-about --locked`)",
    )?;
    let generated = source::read(&notices).map_err(Failure::new)?;
    let committed = source::read(&root.join(NOTICES)).map_err(Failure::new)?;
    compare_notices(&generated, &committed).map_err(Failure::new)?;

    let lock = source::read(&root.join("Cargo.lock")).map_err(Failure::new)?;
    let time = tool::source_time()
        .ok_or_else(|| Failure::new("the SBOM needs the time of the commit: run this in a checkout, or set SOURCE_DATE_EPOCH"))?;
    let document = sbom::document(&deps::read()?, &lock, &tool::utc(time)).map_err(Failure::new)?;
    let path = out.join(SBOM);
    std::fs::write(&path, json::write(&document)).map_err(|error| failed(&path, &error))?;
    println!("xtask: staged {} in {}", rids.join(", "), out.display());
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids::System;
    use crate::symbols::fixtures;

    /// A folder for one test, which is removed at its end.
    struct Folder(PathBuf);

    impl Folder {
        fn new(name: &str) -> Self {
            Self(
                tool::native_root()
                    .join("target")
                    .join(format!("pack-test-{name}-{}", std::process::id())),
            )
        }

        fn write(&self, file: &str, bytes: &[u8]) {
            let path = self.0.join(file);
            std::fs::create_dir_all(path.parent().unwrap()).unwrap();
            std::fs::write(path, bytes).unwrap();
        }

        /// The outputs of builds, whose libraries have the ID that their symbols have.
        fn write_builds(&self, rids: impl Iterator<Item = Rid>) {
            for rid in rids {
                let library = match rid.system() {
                    System::Windows => fixtures::pe(),
                    System::MacOs => fixtures::macho(7),
                    _ => fixtures::elf(7),
                };
                let folder = format!("in/{}", rid.rid);
                self.write(&format!("{folder}/{}", rid.artifact), &library);
                self.write(&format!("{folder}/{}", size::REPORT), b"{}");
                if let Some(symbols) = symbols::file_of(&rid) {
                    let inner = match rid.system() {
                        System::MacOs => format!("/Contents/Resources/DWARF/{}", rid.artifact),
                        _ => String::new(),
                    };
                    self.write(&format!("{folder}/{symbols}{inner}"), &library);
                }
            }
        }

        fn stage(&self, out: &str, partial: bool) -> Result<Vec<&'static str>, Failure> {
            let [artifacts, out, symbols] = ["in", out, "symbols"].map(|name| self.0.join(name));
            stage(&artifacts, &out, Some(&symbols), partial)
        }
    }

    impl Drop for Folder {
        fn drop(&mut self) {
            let _ = std::fs::remove_dir_all(&self.0);
        }
    }

    fn names(folder: &Path) -> Vec<String> {
        let mut names: Vec<String> = std::fs::read_dir(folder)
            .unwrap()
            .map(|entry| entry.unwrap().file_name().to_string_lossy().into_owned())
            .collect();
        names.sort();
        names
    }

    #[test]
    fn a_release_has_every_library_and_no_symbol_file() {
        let folder = Folder::new("complete");
        let shipped = || rids::ALL.into_iter().filter(|rid| !rid.is_best_effort());
        folder.write_builds(shipped());

        let expected: Vec<&str> = shipped().map(|rid| rid.rid).collect();
        assert_eq!(folder.stage("out", false), Ok(expected.clone()));
        for rid in shipped() {
            let native = folder.0.join("out/runtimes").join(rid.rid).join("native");
            assert_eq!(names(&native), [rid.artifact]);
        }
        let symbols = names(&folder.0.join("symbols"));
        assert_eq!(symbols.len(), 14, "{symbols:?}");
        assert!(symbols.contains(&"win-x64-0403020106050807090A0B0C0D0E0F10A".to_owned()));
        assert!(symbols.contains(&format!("osx-arm64-{}", "07".repeat(16))));
        assert!(symbols.contains(&format!("linux-x64-{}", "07".repeat(20))));
    }

    #[test]
    fn a_missing_library_is_refused_unless_the_package_is_partial() {
        let folder = Folder::new("missing");
        folder.write_builds(rids::ALL.into_iter().filter(|rid| rid.rid == "win-x64"));

        let message = folder.stage("out", false).unwrap_err().message;
        assert!(message.contains("linux-x64: a release needs this library"));
        assert!(!message.contains("browser-wasm"), "it may fail: {message}");
        assert!(!folder.0.join("out").exists());
        assert_eq!(folder.stage("out", true), Ok(vec!["win-x64"]));
    }

    #[test]
    fn what_belongs_to_no_build_is_refused() {
        let folder = Folder::new("odd");
        let given = ["win-x64", "linux-x64", "linux-arm64", "ios-arm64"];
        folder.write_builds(rids::ALL.into_iter().filter(|rid| given.contains(&rid.rid)));
        folder.write("in/plan9-x64/powersharp_render.dll", b"");
        folder.write("in/osx-x64/size-report.json", b"{}");
        folder.write("in/ios-arm64/notes.txt", b"");
        folder.write(
            "in/linux-arm64/libpowersharp_render.so.debug",
            &fixtures::elf(8),
        );
        std::fs::remove_file(folder.0.join("in/linux-x64/libpowersharp_render.so.debug")).unwrap();

        let message = folder.stage("out", true).unwrap_err().message;
        for problem in [
            "plan9-x64: this is no RID",
            "linux-x64: the symbol file libpowersharp_render.so.debug is missing",
            "linux-arm64: the library has the build ID 0707070707070707070707070707070707070707 and its symbol file 08",
            "osx-x64: the library libpowersharp_render.dylib is missing",
            "ios-arm64: no build writes the file notes.txt",
        ] {
            assert!(message.contains(problem), "{message}");
        }
        assert!(!folder.0.join("out").exists());
    }

    #[test]
    fn stale_notices_are_refused() {
        assert_eq!(compare_notices("a\nb\n", "a\r\nb\r\n"), Ok(()));
        let problem = compare_notices("a\n", "b\n").unwrap_err();
        assert!(problem.contains("cargo about generate"), "{problem}");
    }

    #[test]
    fn the_notices_are_generated_like_in_the_workflow() {
        let line = tool::display(&about(Path::new(NOTICES)));
        let command = line.split_once(" about ").unwrap().1;
        let workflow =
            source::read(&tool::native_root().join("../.github/workflows/native.yml")).unwrap();
        assert!(
            workflow.contains(&format!("cargo about {command}")),
            "{command}"
        );
    }
}
