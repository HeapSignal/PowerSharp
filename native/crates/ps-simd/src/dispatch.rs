//! The choice of the kernels (FR-NAT-150, FR-NAT-152).

#[cfg(any(
    target_arch = "x86_64",
    all(target_arch = "aarch64", target_endian = "little")
))]
use crate::detect;
use crate::kernels::Kernels;
use crate::scalar;

/// An instruction set with kernels.
#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub enum Level {
    /// No SIMD instructions by hand. The reference.
    Scalar,
    /// SSE4.1.
    Sse41,
    /// AVX2.
    Avx2,
    /// AVX-512.
    Avx512,
    /// NEON.
    Neon,
    /// WebAssembly `simd128`.
    Simd128,
}

impl Level {
    /// Every level, the lowest first.
    pub const ALL: [Self; 6] = [
        Self::Scalar,
        Self::Sse41,
        Self::Avx2,
        Self::Avx512,
        Self::Neon,
        Self::Simd128,
    ];

    /// Whether the core chooses this level by itself. AVX-512 is only used where `simd_override` asks for it: some processors lower
    /// their clock for it, and `docs/native/avx512-evaluation.md` says what has to be measured before that changes.
    #[must_use]
    pub const fn is_automatic(self) -> bool {
        !matches!(self, Self::Avx512)
    }
}

impl Kernels {
    /// The kernels of a level; `None` when the CPU lacks it or this build has none for it.
    #[must_use]
    pub fn of(level: Level) -> Option<&'static Self> {
        match level {
            Level::Scalar => Some(&scalar::KERNELS),
            #[cfg(all(target_arch = "aarch64", target_endian = "little"))]
            Level::Neon if detect::features() & detect::NEON != 0 => Some(&crate::aarch64::KERNELS),
            #[cfg(target_arch = "x86_64")]
            Level::Sse41 if detect::features() & detect::SSE41 != 0 => {
                Some(&crate::x86::sse41::KERNELS)
            }
            #[cfg(target_arch = "x86_64")]
            Level::Avx2 if detect::features() & detect::AVX2 != 0 => {
                Some(&crate::x86::avx2::KERNELS)
            }
            #[cfg(target_arch = "x86_64")]
            Level::Avx512 if detect::features() & detect::AVX512 != 0 => {
                Some(&crate::x86::avx512::KERNELS)
            }
            // A property of the build and not of the computer.
            #[cfg(all(target_arch = "wasm32", target_feature = "simd128"))]
            Level::Simd128 => Some(&crate::wasm::simd128::KERNELS),
            _ => None,
        }
    }

    /// The kernels of the highest level that there is and that is chosen without being asked for.
    #[must_use]
    pub fn best() -> &'static Self {
        let mut levels = Level::ALL
            .into_iter()
            .rev()
            .filter(|level| level.is_automatic());
        levels.find_map(Self::of).unwrap_or(&scalar::KERNELS)
    }
}
