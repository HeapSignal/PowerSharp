//! `cargo xtask build --rid <rid> [--out <dir>]` (spec 26 FR-NAT-006, FR-NAT-120..123, FR-NAT-217, section 6.5).
//!
//! Builds the release library of a RID and writes to `<out>/<rid>/`:
//!
//! - the stripped library, under the name of section 6.5, which is the asset of the package;
//! - its symbol file (FR-PLT-035): the PDB, the `.dSYM` folder, or for ELF a `.debug` file with the same build ID. The `.dwp` file of cargo has
//!   no build ID and needs the part of the debug information that is stripped, so ELF libraries are linked with all of it, and
//!   `rust-objcopy` of the toolchain divides them;
//! - `size-report.json` (`size.rs`).
//!
//! The library is refused when it exports more than `ps_get_api`, needs something that the system of the RID may not have, or is larger than
//! its budget. The flags are the ones that make two builds equal (FR-NAT-213): the static ones are in `.cargo/config.toml`, and the paths of the
//! machine are replaced here.
//!
//! What builds a RID: `cargo` with the linker of the system for Windows and Apple, `cargo zigbuild` for Linux, which links against
//! the symbols of glibc 2.17 whatever the machine has (FR-NAT-121), `cargo` with the NDK for Android (`android.rs`), and `cargo` with the cross
//! compiler of Ubuntu for RISC-V and LoongArch (FR-NAT-125), which glibc 2.17 did not know.

use std::path::{Path, PathBuf};
use std::process::Command;

use crate::android;
use crate::apple;
use crate::elf;
use crate::exports;
use crate::pdb;
use crate::rids::{Rid, System};
use crate::size;
use crate::tool::{self, Failure, Outcome};
use crate::wasm;

/// The cargo package that builds the library.
pub const PACKAGE: &str = "powersharp-render";

/// The arguments of cargo that build the library of `rid`.
///
/// Apple systems besides macOS and WebAssembly get a static library alone, because their dynamic one would need the SDK of the system to be
/// linked and is not shipped.
#[must_use]
pub fn build_arguments(rid: &Rid) -> Vec<String> {
    let system = rid.system();
    let command = match system {
        System::Glibc | System::Musl => "zigbuild",
        _ if rid.is_static() => "rustc",
        _ => "build",
    };
    let mut triple = rid.triple.to_owned();
    if system == System::Glibc {
        triple.push_str(&format!(".{}.{}", elf::GLIBC.0, elf::GLIBC.1));
    }
    let mut arguments: Vec<String> = [
        command,
        "--release",
        "--locked",
        "--target",
        &triple,
        "-p",
        PACKAGE,
    ]
    .iter()
    .map(|argument| (*argument).to_owned())
    .collect();
    if rid.is_static() {
        arguments.extend(["--crate-type".into(), "staticlib".into()]);
    }
    if rid.is_elf() {
        // All debug information stays in the file until `divide` takes it out.
        for setting in ["strip='none'", "split-debuginfo='off'"] {
            arguments.extend(["--config".into(), format!("profile.release.{setting}")]);
        }
    }
    arguments
}

/// The flags of rustc for one build: paths that are the same on every machine, and what a RID needs beside `.cargo/config.toml`.
#[must_use]
pub fn rust_flags(rid: &Rid, remaps: &[(PathBuf, &str)]) -> Vec<String> {
    let mut flags: Vec<String> = remaps
        .iter()
        .map(|(from, to)| format!("--remap-path-prefix={}={to}", from.display()))
        .collect();
    if rid.system() == System::Musl {
        // rustc makes no dynamic library with the C library inside, and a second one in a process would not work: nothing starts it.
        flags.push("-Ctarget-feature=-crt-static".into());
    }
    if rid.system() == System::Windows {
        // With more threads the linker merges the types of the object files into the PDB in another order each time.
        flags.push("-Clink-arg=/PDBTHREADS:1".into());
    }
    if rid.system() == System::MacOs {
        // The linker computes LC_UUID from a list of the object files too, whose paths become relative to the workspace.
        flags.push("-Clink-arg=-Wl,-oso_prefix,.".into());
    }
    flags
}

/// The folders whose paths would get into the debug information and the texts of panics.
fn remaps(root: &Path) -> Vec<(PathBuf, &'static str)> {
    let home = std::env::var_os("HOME").or_else(|| std::env::var_os("USERPROFILE"));
    let folder = |variable: &str, default: &str| {
        std::env::var_os(variable)
            .map(PathBuf::from)
            .or_else(|| home.as_ref().map(|home| Path::new(home).join(default)))
    };
    let mut remaps = vec![(root.to_path_buf(), "/powersharp/native")];
    if let Some(path) = folder("CARGO_HOME", ".cargo") {
        remaps.push((path, "/cargo-home"));
    }
    if let Some(path) = folder("RUSTUP_HOME", ".rustup") {
        remaps.push((path, "/rustup-home"));
    }
    remaps
}

/// What rustc 1.101 passes to the linker of every Linux system on arm64: a repair for a defect of the first Cortex-A53, which rewrites some
/// `ADRP` instructions. Zig 0.17 refuses it as an "unsupported linker arg", so the library is linked without it, as it was with
/// the versions of rustc that did not ask for it.
const UNKNOWN_TO_ZIG: &str = "-Wl,--fix-cortex-a53-843419";

/// A program that calls the linker of `cargo zigbuild` without the argument that Zig refuses.
///
/// `cargo zigbuild` names its own linker in `variable`, which the linker of a build still sees, and a linker that is given with `--config`
/// goes before that variable.
fn linker_script(variable: &str) -> String {
    format!(
        "#!/bin/sh\n\
         # Written by `cargo xtask build`: the linker of Zig refuses an argument that rustc always passes for arm64.\n\
         for argument do\n  \
           shift\n  \
           if [ \"$argument\" != '{UNKNOWN_TO_ZIG}' ]; then set -- \"$@\" \"$argument\"; fi\n\
         done\n\
         exec \"${{{variable}:?cargo zigbuild sets it}}\" \"$@\"\n"
    )
}

/// Writes [`linker_script`] for `rid` to `folder` and returns its path; `None` for a RID that Zig links as it is.
fn linker_for_zig(rid: &Rid, folder: &Path) -> Result<Option<PathBuf>, Failure> {
    let is_linked_by_zig = matches!(rid.system(), System::Glibc | System::Musl);
    if !is_linked_by_zig || !rid.triple.starts_with("aarch64-") {
        return Ok(None);
    }
    // The name says nothing that rustc would take for a kind of linker.
    let path = folder.join(format!("link-with-zig-{}.sh", rid.rid));
    let failed =
        |error: std::io::Error| Failure::new(format!("cannot write {}: {error}", path.display()));
    let text = linker_script(&tool::target_variable(rid.triple, "LINKER"));
    std::fs::create_dir_all(folder).map_err(failed)?;
    std::fs::write(&path, text).map_err(failed)?;
    #[cfg(unix)]
    {
        use std::os::unix::fs::PermissionsExt;
        std::fs::set_permissions(&path, std::fs::Permissions::from_mode(0o755)).map_err(failed)?;
    }
    Ok(Some(path))
}

/// The compiler of Ubuntu 24.04 for a system on another processor.
#[derive(Debug, Clone, Copy)]
pub struct CrossCompiler {
    /// What the names of the programs and the folder of the system begin with.
    prefix: &'static str,
    /// The version in the names of the programs. Ubuntu has no compiler without one for LoongArch.
    version: &'static str,
    /// The emulator of qemu-user.
    emulator: &'static str,
}

impl CrossCompiler {
    /// The compiler for `rid`, a row of [`System::NewGlibc`].
    #[must_use]
    pub fn of(rid: &Rid) -> Self {
        if rid.triple.starts_with("riscv64") {
            Self {
                prefix: "riscv64-linux-gnu",
                version: "",
                emulator: "qemu-riscv64",
            }
        } else {
            Self {
                prefix: "loongarch64-linux-gnu",
                version: "-14",
                emulator: "qemu-loongarch64",
            }
        }
    }

    /// The variables that cargo and the crate `cc` take the programs from.
    #[must_use]
    pub fn variables(&self, rid: &Rid) -> [(String, String); 3] {
        let triple = rid.triple.replace('-', "_");
        let program = |name: &str| format!("{}-{name}{}", self.prefix, self.version);
        [
            (tool::target_variable(rid.triple, "LINKER"), program("gcc")),
            (format!("CC_{triple}"), program("gcc")),
            (format!("CXX_{triple}"), program("g++")),
        ]
    }

    /// The emulator with the libraries that belong to the compiler.
    #[must_use]
    pub fn emulator(&self) -> String {
        format!("{} -L /usr/{}", self.emulator, self.prefix)
    }
}

/// The build of `rid`.
fn command(rid: &Rid, root: &Path, target_directory: &Path) -> Result<Command, Failure> {
    let mut cargo = tool::cargo();
    cargo.args(build_arguments(rid));
    let flags: Vec<String> = rust_flags(rid, &remaps(root))
        .iter()
        .map(|flag| format!("'{flag}'"))
        .collect();
    // With `--config` they join the flags of .cargo/config.toml, which the variable RUSTFLAGS would replace.
    cargo.args([
        "--config".to_owned(),
        format!("target.{}.rustflags=[{}]", rid.triple, flags.join(", ")),
    ]);
    if let Some(linker) = linker_for_zig(rid, target_directory)? {
        cargo.args([
            "--config".to_owned(),
            format!("target.{}.linker='{}'", rid.triple, linker.display()),
        ]);
    }
    if rid.system() == System::Android {
        cargo.envs(android::environment(rid)?);
    }
    if rid.system() == System::NewGlibc {
        let variables = CrossCompiler::of(rid).variables(rid);
        cargo.envs(
            variables
                .into_iter()
                .filter(|(name, _)| std::env::var_os(name).is_none()),
        );
    }
    cargo
        .env("CARGO_INCREMENTAL", "0")
        .env("ZERO_AR_DATE", "1")
        .env_remove("RUSTFLAGS")
        .env_remove("CARGO_ENCODED_RUSTFLAGS");
    if let Some(time) = tool::source_time() {
        cargo.env("SOURCE_DATE_EPOCH", time.to_string());
    }
    Ok(cargo)
}

/// Where cargo leaves the artifact: `<target>/<triple>/release/<file>` for a build with `--target`, and
/// `<target>/release/<file>` for a host build without one.
#[must_use]
pub fn artifact_path(target_directory: &Path, triple: Option<&str>, artifact: &str) -> PathBuf {
    let mut path = target_directory.to_path_buf();
    if let Some(triple) = triple {
        path.push(triple);
    }
    path.push("release");
    path.push(artifact);
    path
}

/// The default output folder: `<target directory>/dist`.
#[must_use]
pub fn default_out(target_directory: &Path) -> PathBuf {
    target_directory.join("dist")
}

/// `rust-objcopy`, which the toolchain has beside its linker, or `llvm-objcopy` of its component `llvm-tools`.
fn objcopy() -> Result<PathBuf, Failure> {
    let mut rustc = tool::rustc();
    rustc.args(["--print", "target-libdir"]);
    let folder = tool::capture(&mut rustc, "rustc --print target-libdir")?;
    let tools = Path::new(folder.trim()).with_file_name("bin");
    ["rust-objcopy", "llvm-objcopy"]
        .map(|name| tools.join(format!("{name}{}", std::env::consts::EXE_SUFFIX)))
        .into_iter()
        .find(|path| path.is_file())
        .ok_or_else(|| {
            Failure::new(format!(
                "the toolchain has no objcopy in {}; its component llvm-tools has one",
                tools.display()
            ))
        })
}

/// Copies `library` without debug information to `out`, and that information of an ELF file to `<out>.debug`.
fn divide(rid: &Rid, library: &Path, out: &Path) -> Outcome {
    let program = objcopy()?;
    let mut strip = Command::new(&program);
    // A static library keeps the symbols that the linker of the app needs.
    strip
        .arg(if rid.is_static() {
            "--strip-debug"
        } else {
            "--strip-all"
        })
        .args([library, out]);
    if rid.system() == System::Browser {
        strip.args(wasm::feature_arguments(out)?);
    }
    tool::run(&mut strip, "rust-objcopy")?;
    if rid.is_static() {
        return Ok(());
    }
    let mut keep = Command::new(&program);
    keep.arg("--only-keep-debug")
        .arg(library)
        .arg(symbol_file(out, "debug"));
    tool::run(&mut keep, "rust-objcopy")
}

/// `<library>.<extension>`.
fn symbol_file(library: &Path, extension: &str) -> PathBuf {
    let mut name = library.as_os_str().to_owned();
    name.push(".");
    name.push(extension);
    name.into()
}

/// Copies the library and its symbol file, with `folders` under their other names, to `folder` and returns the path of the library there.
fn collect(
    rid: &Rid,
    artifact: &Path,
    folder: &Path,
    folders: &pdb::Folders,
) -> Result<PathBuf, Failure> {
    let library = folder.join(rid.artifact);
    if rid.is_elf() || rid.is_static() {
        divide(rid, artifact, &library)?;
        return Ok(library);
    }
    tool::copy(artifact, &library)?;
    let symbols = match rid.system() {
        System::Windows => artifact.with_extension("pdb"),
        _ => symbol_file(artifact, "dSYM"),
    };
    if !symbols.exists() {
        return Err(Failure::new(format!(
            "the build left no symbol file {} (FR-PLT-035)",
            symbols.display()
        )));
    }
    if let Some(name) = symbols.file_name() {
        let copied = folder.join(name);
        tool::copy(&symbols, &copied)?;
        if rid.system() == System::Windows {
            clean_database(&copied, folders)?;
        }
        remove_relocation_map(&copied)?;
    }
    Ok(library)
}

/// Takes the paths of this build out of a PDB. The linker of Microsoft has no option for that ([`pdb`]).
fn clean_database(path: &Path, folders: &pdb::Folders) -> Outcome {
    let failed = |what: &str, error: &dyn std::fmt::Display| {
        Failure::new(format!("cannot {what} {}: {error}", path.display()))
    };
    let data = std::fs::read(path).map_err(|error| failed("read", &error))?;
    let cleaned = pdb::clean(&data, folders)
        .map_err(|error| failed("take the paths of this build out of", &error))?;
    std::fs::write(path, cleaned).map_err(|error| failed("write", &error))
}

/// Removes the relocation map of a `.dSYM` folder. dsymutil writes it for tools that change a library after it is linked, no debugger
/// reads it, and it has the path of the library on this machine, which must not be in what ships (FR-NAT-213).
fn remove_relocation_map(symbols: &Path) -> Outcome {
    let map = symbols
        .join("Contents")
        .join("Resources")
        .join("Relocations");
    if map.is_dir() {
        std::fs::remove_dir_all(&map)
            .map_err(|error| Failure::new(format!("cannot remove {}: {error}", map.display())))?;
    }
    Ok(())
}

/// What is wrong with the shared object of `rid`.
#[must_use]
pub fn elf_problems(rid: &Rid, elf: &elf::Elf) -> Vec<String> {
    let mut problems = match rid.system() {
        System::Glibc => elf::too_new_for_glibc(elf),
        System::Musl => elf::needed_with_musl(elf),
        System::Android => elf::too_small_for_android(elf),
        _ => Vec::new(),
    };
    if elf.build_id.is_none() {
        problems.push("it has no build ID, which its symbol file needs (FR-PLT-035)".into());
    }
    problems
}

/// Checks that the library asks for nothing that the system of the RID may not have.
fn check_needs(rid: &Rid, library: &Path) -> Outcome {
    let read = |path: &Path| {
        std::fs::read(path)
            .map_err(|error| Failure::new(format!("cannot read {}: {error}", path.display())))
    };
    let named =
        |message: String| Failure::new(format!("{} is refused: {message}", library.display()));
    let problems = if rid.is_elf() {
        let elf = elf::read(&read(library)?).map_err(named)?;
        let symbols = elf::read(&read(&symbol_file(library, "debug"))?).map_err(named)?;
        let mut problems = elf_problems(rid, &elf);
        if symbols.build_id != elf.build_id {
            problems.push("its symbol file has another build ID (FR-PLT-035)".into());
        }
        if let Some(id) = &elf.build_id {
            println!("xtask: build ID {id}, needs {}", elf.needed.join(", "));
        }
        problems
    } else if rid.system() == System::Windows {
        exports::needed_c_runtimes(&read(library)?).map_err(named)?
    } else {
        Vec::new()
    };
    if problems.is_empty() {
        Ok(())
    } else {
        Err(named(problems.join("; ")))
    }
}

/// Builds the release library of `rid` and writes it with its symbol file and its size to `<out>/<rid>/`.
///
/// # Errors
///
/// Returns a [`Failure`] when the Rust target or a tool is not installed, cargo fails, a check refuses the library, or a file cannot be written.
pub fn run(rid: Rid, out: Option<PathBuf>) -> Outcome {
    let metadata = tool::read_metadata()?;
    tool::ensure_target_installed(rid.triple)?;
    let mut cargo = command(&rid, &tool::native_root(), &metadata.target_directory)?;
    if rid.is_apple_static() {
        apple::add_link_report(&mut cargo);
    }
    let log = tool::run_logged(&mut cargo, &format!("the build for {}", rid.rid)).map_err(
        |failure| {
            Failure::new(format!(
                "{}\nIf the failure is a missing linker, SDK or cargo command for {}, install it; xtask does not. \
                 `cargo zigbuild`, which builds for Linux, is `cargo-zigbuild` with Zig.",
                failure.message, rid.triple
            ))
        },
    )?;

    let artifact = artifact_path(&metadata.target_directory, Some(rid.triple), rid.artifact);
    if !artifact.is_file() {
        return Err(Failure::new(format!(
            "the build succeeded but {} does not exist; spec 26 section 6.5 expects `{}` for {}",
            artifact.display(),
            rid.artifact,
            rid.rid
        )));
    }

    let out = match out {
        Some(path) => std::env::current_dir()
            .map_err(|error| Failure::new(format!("cannot read the current directory: {error}")))?
            .join(path),
        None => default_out(&metadata.target_directory),
    };
    let folder = out.join(rid.rid);
    // Files of an earlier build would be taken for those of this one.
    if folder.is_dir() {
        std::fs::remove_dir_all(&folder).map_err(|error| {
            Failure::new(format!("cannot remove {}: {error}", folder.display()))
        })?;
    }
    std::fs::create_dir_all(&folder)
        .map_err(|error| Failure::new(format!("cannot create {}: {error}", folder.display())))?;
    // The folder of cargo may lie elsewhere (`CARGO_TARGET_DIR`).
    let mut folders = vec![(
        metadata.target_directory.clone(),
        "/powersharp/native/target",
    )];
    folders.extend(remaps(&tool::native_root()));
    let library = collect(&rid, &artifact, &folder, &folders)?;
    println!("xtask: wrote {}", library.display());

    check_needs(&rid, &library)?;
    if rid.is_apple_static() {
        apple::check(&rid, &library, &log)?;
    } else if !rid.is_static() {
        exports::check_library(&library)?;
    }
    size::check(&rid, &library, &folder)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;

    fn arguments(rid: &str) -> String {
        build_arguments(&rids::find(rid).unwrap()).join(" ")
    }

    #[test]
    fn every_build_is_release_locked_and_targeted() {
        for rid in rids::ALL {
            let line = build_arguments(&rid).join(" ");
            assert!(
                line.contains(&format!("--release --locked --target {}", rid.triple)),
                "{line}"
            );
        }
        assert_eq!(
            arguments("win-x64"),
            "build --release --locked --target x86_64-pc-windows-msvc -p powersharp-render"
        );
    }

    #[test]
    fn the_symbols_for_macos_have_no_path_of_the_machine() {
        let root = std::env::temp_dir().join(format!("xtask-dsym-{}", std::process::id()));
        let resources = root.join("a.dylib.dSYM").join("Contents").join("Resources");
        for part in ["DWARF", "Relocations/aarch64"] {
            std::fs::create_dir_all(resources.join(part)).unwrap();
        }
        std::fs::write(
            resources.join("Relocations/aarch64/a.dylib.yml"),
            "binary-path: '/home/me/a.dylib'",
        )
        .unwrap();

        remove_relocation_map(&root.join("a.dylib.dSYM")).unwrap();
        // A folder without the map stays as it is.
        remove_relocation_map(&root.join("a.dylib.dSYM")).unwrap();

        let left: Vec<_> = std::fs::read_dir(&resources)
            .unwrap()
            .map(|entry| entry.unwrap().file_name())
            .collect();
        std::fs::remove_dir_all(&root).unwrap();
        assert_eq!(left, ["DWARF"]);
    }

    #[test]
    fn linux_is_linked_for_glibc_2_17() {
        assert!(arguments("linux-arm").starts_with(
            "zigbuild --release --locked --target armv7-unknown-linux-gnueabihf.2.17 -p"
        ));
        assert!(arguments("linux-musl-x64").contains("--target x86_64-unknown-linux-musl -p"));
        // The C libraries of these two are newer than 2.17.
        assert!(
            arguments("linux-riscv64")
                .starts_with("build --release --locked --target riscv64gc-unknown-linux-gnu -p")
        );
    }

    #[test]
    fn only_arm64_with_zig_has_a_linker_script() {
        let folder = tool::native_root().join("target").join("xtask-linker");
        for rid in rids::ALL {
            let script = linker_for_zig(&rid, &folder).unwrap();
            assert_eq!(
                script.is_some(),
                ["linux-arm64", "linux-musl-arm64"].contains(&rid.rid),
                "{}",
                rid.rid
            );
        }
    }

    /// The linker of the build is a program that writes its arguments, one on each line. Not in the simulator of iOS or on Android, where
    /// the tests of every crate run too: no program of the computer starts there, and nothing is built there.
    #[cfg(any(target_os = "linux", target_os = "macos"))]
    #[test]
    fn the_linker_script_leaves_out_what_zig_refuses_and_nothing_else() {
        let rid = rids::find("linux-arm64").unwrap();
        let folder = tool::native_root().join("target").join("xtask-linker-run");
        let script = linker_for_zig(&rid, &folder).unwrap().unwrap();
        let mut link = Command::new(script);
        // `printf` takes its first argument for the format.
        link.env("CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER", "printf")
            .args([
                "%s\\n",
                "-o",
                "a b.so",
                UNKNOWN_TO_ZIG,
                "$x",
                "",
                "-Wl,--build-id=sha1",
            ]);

        let output = tool::capture(&mut link, "the linker script").unwrap();

        assert_eq!(output, "-o\na b.so\n$x\n\n-Wl,--build-id=sha1\n");
    }

    #[test]
    fn a_static_library_is_built_without_the_dynamic_one() {
        for rid in rids::ALL {
            let line = build_arguments(&rid).join(" ");
            assert_eq!(
                line.starts_with("rustc ") && line.contains("--crate-type staticlib"),
                rid.is_static(),
                "{line}"
            );
        }
    }

    #[test]
    fn an_elf_library_keeps_its_debug_information_for_the_symbol_file() {
        for rid in rids::ALL {
            let line = build_arguments(&rid).join(" ");
            assert_eq!(
                line.contains("profile.release.strip='none'"),
                rid.is_elf(),
                "{line}"
            );
        }
        assert_eq!(
            symbol_file(Path::new("libx.so"), "debug"),
            Path::new("libx.so.debug")
        );
    }

    #[test]
    fn the_paths_of_the_machine_are_replaced() {
        let remaps = [(PathBuf::from("/home/me/native"), "/powersharp/native")];
        let flags = |rid: &str| rust_flags(&rids::find(rid).unwrap(), &remaps);

        assert_eq!(
            flags("linux-x64"),
            ["--remap-path-prefix=/home/me/native=/powersharp/native"]
        );
        assert!(flags("linux-musl-x64").contains(&"-Ctarget-feature=-crt-static".to_owned()));
        assert!(flags("osx-x64").contains(&"-Clink-arg=-Wl,-oso_prefix,.".to_owned()));
        assert!(flags("win-arm64").contains(&"-Clink-arg=/PDBTHREADS:1".to_owned()));
        assert_eq!(flags("ios-arm64").len(), 1);
    }

    #[test]
    fn a_library_is_judged_by_the_rules_of_its_system() {
        let elf = elf::Elf {
            alignments: vec![0x1000],
            needed: vec!["libgcc_s.so.1".into()],
            versions: vec![("libc.so.6".into(), "GLIBC_2.18".into())],
            exports: vec!["ps_get_api".into()],
            build_id: Some("00".into()),
        };
        let problems = |rid: &str| elf_problems(&rids::find(rid).unwrap(), &elf).join(";");

        assert!(problems("linux-x64").contains("GLIBC_2.18"));
        assert!(problems("linux-musl-x64").contains("libgcc_s.so.1"));
        assert!(problems("android-x86").contains("0x1000"));
        assert_eq!(problems("linux-riscv64"), "");
        let without = elf::Elf::default();
        let problems = elf_problems(&rids::find("linux-x64").unwrap(), &without);
        assert!(problems.join(";").contains("no build ID"));
    }

    #[test]
    fn the_artifact_lives_under_the_target_triple_for_a_targeted_build() {
        let target = Path::new("t");

        assert_eq!(
            artifact_path(
                target,
                Some("x86_64-pc-windows-msvc"),
                "powersharp_render.dll"
            ),
            Path::new("t")
                .join("x86_64-pc-windows-msvc")
                .join("release")
                .join("powersharp_render.dll")
        );
        assert_eq!(
            artifact_path(target, None, "libpowersharp_render.so"),
            Path::new("t")
                .join("release")
                .join("libpowersharp_render.so")
        );
    }

    #[test]
    fn the_default_out_folder_is_dist_under_the_target_directory() {
        assert_eq!(default_out(Path::new("t")), Path::new("t").join("dist"));
    }

    #[test]
    fn every_rid_has_an_artifact_name_in_the_build_output() {
        for rid in rids::ALL {
            let path = artifact_path(Path::new("t"), Some(rid.triple), rid.artifact);
            assert!(path.ends_with(rid.artifact));
        }
    }
}
