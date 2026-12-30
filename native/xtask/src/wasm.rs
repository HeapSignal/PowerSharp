//! WebAssembly (spec 26 FR-NAT-124, FR-NAT-153, T26.12.05, T26.11.07).
//!
//! The library for browser-wasm is static. .NET links it into its runtime with the Emscripten of its workload `wasm-tools`, which is years older than
//! the LLVM of rustc. A build of the library needs no Emscripten; the tests are programs and need `emcc` and `node` on the path. The Emscripten
//! of the workload does for them too, so the version is the one that the pinned SDK of .NET has (`eng/ci/emscripten-env.sh`).

use std::path::{Path, PathBuf};

use crate::rids::Rid;
use crate::tool::{self, Failure, Outcome};

/// The section that lists what an object uses.
const SECTION: &str = "target_features";

/// The features that rustc 1.100 compiles for and that Emscripten 3.1.56 knows. The list of rustc has `bulk-memory-opt` and
/// `call-indirect-overlong` too, for which the optimizer of that Emscripten ends with "Unknown option". The first is a part of `bulk-memory`, and
/// the second says how a number is written.
const FEATURES: [&str; 6] = [
    "bulk-memory",
    "multivalue",
    "mutable-globals",
    "nontrapping-fptoint",
    "reference-types",
    "sign-ext",
];

/// The bytes of the section: the count, and for each feature `+` (used), its length and its name. No number is above 127, so each is one byte.
fn section() -> Vec<u8> {
    let byte = |number: usize| u8::try_from(number).unwrap_or(u8::MAX);
    let mut bytes = vec![byte(FEATURES.len())];
    for feature in FEATURES {
        bytes.extend([b'+', byte(feature.len())]);
        bytes.extend(feature.as_bytes());
    }
    bytes
}

/// The arguments of objcopy that replace the list of features in every object of the library `out`.
///
/// # Errors
///
/// Returns a [`Failure`] when the file with the list cannot be written.
pub fn feature_arguments(out: &Path) -> Result<Vec<String>, Failure> {
    // Beside the folder of the library, whose files are shipped.
    let folder = tool::read_metadata()?.target_directory;
    let file = folder.join(format!(
        "{SECTION}-{}.bin",
        out.file_name()
            .map(|name| name.to_string_lossy().into_owned())
            .unwrap_or_default()
    ));
    std::fs::write(&file, section())
        .map_err(|error| Failure::new(format!("cannot write {}: {error}", file.display())))?;
    Ok(vec![
        format!("--remove-section={SECTION}"),
        format!("--add-section={SECTION}={}", file.display()),
    ])
}

/// A `cargo test` of what this system can run: the tests of the other crates need files or threads. With `simd` the build has the `simd128`
/// kernels, and a target folder of its own.
fn arguments(rid: &Rid, simd: bool, target_directory: &Path) -> Vec<String> {
    let folder: PathBuf = target_directory.join(if simd { "wasm-simd128" } else { "wasm" });
    let mut arguments: Vec<String> = ["test", "--locked", "--target", rid.triple, "--target-dir"]
        .map(str::to_owned)
        .into();
    arguments.push(folder.display().to_string());
    for test in [
        ["-p", "ps-simd", "--test", "wasm"],
        ["-p", "ps-simd", "--test", "detect"],
        ["-p", "ps-compose", "--test", "pool_wasm"],
    ] {
        arguments.extend(test.map(str::to_owned));
    }
    if simd {
        arguments.extend([
            "--config".into(),
            format!(
                "target.{}.rustflags=['-Ctarget-feature=+simd128']",
                rid.triple
            ),
        ]);
    }
    arguments
}

/// Runs the tests under Node.js, without the feature `simd128` and with it.
///
/// # Errors
///
/// Returns a [`Failure`] when a build or a test fails.
pub fn test(rid: &Rid) -> Outcome {
    let target_directory = tool::read_metadata()?.target_directory;
    for simd in [false, true] {
        let mut cargo = tool::cargo();
        cargo
            .args(arguments(rid, simd, &target_directory))
            .env_remove("RUSTFLAGS")
            .env_remove("CARGO_ENCODED_RUSTFLAGS");
        let runner = tool::target_variable(rid.triple, "RUNNER");
        if std::env::var_os(&runner).is_none() {
            cargo.env(runner, "node");
        }
        let what = if simd { "with" } else { "without" };
        tool::run(&mut cargo, &format!("cargo test {what} simd128"))?;
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::rids;

    #[test]
    fn the_section_lists_the_features_in_the_order_of_their_names() {
        let bytes = section();
        assert_eq!(bytes.get(..14), Some(b"\x06+\x0bbulk-memory".as_slice()));
        assert!(bytes.ends_with(b"+\x08sign-ext"));
        assert!(FEATURES.is_sorted());
    }

    #[test]
    fn the_tests_run_with_and_without_the_kernels() {
        let rid = rids::find("browser-wasm").unwrap();
        let [scalar, simd] =
            [false, true].map(|simd| arguments(&rid, simd, Path::new("target")).join(" "));
        assert!(scalar.contains("--target wasm32-unknown-emscripten --target-dir"));
        assert!(!scalar.contains("simd128"), "{scalar}");
        assert!(simd.contains("-Ctarget-feature=+simd128"), "{simd}");
        assert!(simd.contains("wasm-simd128"), "a folder of its own: {simd}");
    }
}
