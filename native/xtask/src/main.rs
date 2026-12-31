//! PowerSharp native build tool (spec 26 FR-NAT-006).
//!
//! Run it from anywhere inside `native/` as `cargo xtask <command>` (the alias lives in `.cargo/config.toml`):
//!
//! | Command | What it does |
//! |---|---|
//! | `build --rid <rid> [--out <dir>]` | the release library of a RID (spec 26 section 6.5), its symbol file and its size in `<dir>/<rid>/`, with the checks of `build.rs` |
//! | `test [--rid <rid>] [--bless]` | policy checks, `cargo test --workspace --locked`, and the export check of the release library |
//! | `test --sanitize address` | the tests of every crate, the C harness and the inputs of the fuzz targets under AddressSanitizer and LeakSanitizer; linux-x64 with a nightly toolchain |
//! | `test --miri --avx512` | the comparisons of the x86-64 kernels under Miri, which needs no processor with AVX-512; a nightly toolchain |
//! | `test --miri` | the tests of the crates with `unsafe` code under Miri, each in a process of its own; a nightly toolchain |
//! | `fuzz --target <name> --seconds <n>` | a campaign of one fuzz target (`native/fuzz`) with the counters of the compiler |
//! | `pack --artifacts <dir> --out <dir>` | puts the libraries, the notices and the SBOM together for the .NET package |
//! | `gate --rid <rid> [--parity <file>]` | times both backends with the render suite of the benchmarks and decides whether the core is on by default (spec 26 section 6.4) |
//! | `repro-check --rid <rid>` | builds twice in two folders and compares every file |
//!
//! Exit status: 0 success, 1 a check or command failed, 2 usage error (unknown command, missing or unknown argument).
//!
//! xtask is a build tool, so it may start processes and read files and the environment (`xtask/clippy.toml` lifts the
//! bans of the core crates). It never downloads anything and never runs `rustup`: a missing Rust target or tool is
//! reported with a clear message and the user installs it.

use std::process::ExitCode;

mod android;
mod apple;
mod build;
mod cli;
mod deps;
mod elf;
mod exports;
mod fixtures;
mod fuzz;
mod gate;
mod json;
mod miri;
mod pack;
mod pdb;
mod repro;
mod rids;
mod sanitize;
mod sbom;
mod sha256;
mod simd_scan;
mod size;
mod source;
mod stats;
mod symbols;
mod test;
mod tool;
mod unsafe_report;
mod wasm;

use cli::Command;
use tool::{EXIT_USAGE, Outcome};

fn run(command: Command) -> Outcome {
    match command {
        Command::Build { rid, out } => build::run(rid, out),
        Command::Test { rid, bless } => test::run(rid, bless),
        Command::Sanitize => sanitize::run(),
        Command::Miri { part, jobs } => miri::run(part, jobs),
        Command::MiriAvx512 => miri::run_avx512(),
        Command::Fuzz(options) => fuzz::run(&options),
        Command::RunOnAndroid { program, arguments } => android::run_program(&program, &arguments),
        Command::Pack {
            artifacts,
            out,
            symbols,
            partial,
        } => pack::run(&artifacts, &out, symbols.as_deref(), partial),
        Command::Gate { rid, parity } => gate::run(rid, parity),
        Command::ReproCheck { rid } => repro::run(rid),
        Command::Help => {
            println!("{}", cli::USAGE);
            Ok(())
        }
    }
}

fn main() -> ExitCode {
    let mut arguments = Vec::new();
    for argument in std::env::args_os().skip(1) {
        match argument.into_string() {
            Ok(text) => arguments.push(text),
            Err(_) => {
                eprintln!("xtask: arguments must be valid UTF-8\n\n{}", cli::USAGE);
                return ExitCode::from(EXIT_USAGE);
            }
        }
    }

    let command = match cli::parse(&arguments) {
        Ok(command) => command,
        Err(error) => {
            eprintln!("xtask: {}\n\n{}", error.0, cli::USAGE);
            return ExitCode::from(EXIT_USAGE);
        }
    };

    match run(command) {
        Ok(()) => ExitCode::SUCCESS,
        Err(failure) => {
            eprintln!("xtask: {}", failure.message);
            ExitCode::from(failure.code)
        }
    }
}
