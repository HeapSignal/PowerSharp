//! The operations of the kernels on the 64-byte registers of AVX-512 (F, BW and VL), and the kernels that they make (T26.11.06).
//!
//! The names say the type of an item where it matters: `u8`, `u16`, `u32`, `i32` or `f32`. A comparison gives a register of masks
//! here, with one bit for each item. Nothing needs DQ, which `detect::AVX512` does not promise.

use core::arch::x86_64::*;

use super::sse41::{load_bytes as load_16, store_bytes as store_16};

/// The items of 32 bits in a register, which are also the pixels.
pub(super) const LANES: usize = 16;
/// The bytes of a register.
pub(super) const BYTES: usize = 64;
/// The pixels whose four channels take 32 bits each in a register.
pub(super) const WIDE: usize = 4;

/// The type of the immediate of a shift.
pub(super) type Shift = u32;
pub(super) type Integers = __m512i;
pub(super) type Floats = __m512;
/// For each item of a [`Floats`], whether a comparison is true: one bit.
pub(super) type Mask = __mmask16;

memory!("avx512f,avx512bw,avx512vl": load_bytes, store_bytes, [u8; 64], __m512i, _mm512_loadu_si512, _mm512_storeu_si512);
memory!("avx512f,avx512bw,avx512vl": load_u32, store_u32, [u32; 16], __m512i, _mm512_loadu_si512, _mm512_storeu_si512);

/// Gives an intrinsic the name that all levels share.
macro_rules! same {
    ($($name:ident = $intrinsic:ident($($argument:ident: $type:ty),*) -> $result:ty;)*) => {$(
        #[inline]
        #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
        pub(super) fn $name($($argument: $type),*) -> $result {
            $intrinsic($($argument),*)
        }
    )*};
}

same! {
    splat_u8 = _mm512_set1_epi8(value: i8) -> Integers;
    splat_u16 = _mm512_set1_epi16(value: i16) -> Integers;
    splat_u32 = _mm512_set1_epi32(value: i32) -> Integers;
    add_u16 = _mm512_add_epi16(a: Integers, b: Integers) -> Integers;
    add_u32 = _mm512_add_epi32(a: Integers, b: Integers) -> Integers;
    add_u8 = _mm512_add_epi8(a: Integers, b: Integers) -> Integers;
    add_saturated_u8 = _mm512_adds_epu8(a: Integers, b: Integers) -> Integers;
    multiply_u16 = _mm512_mullo_epi16(a: Integers, b: Integers) -> Integers;
    multiply_u32 = _mm512_mullo_epi32(a: Integers, b: Integers) -> Integers;
    multiply_add_i16 = _mm512_madd_epi16(a: Integers, b: Integers) -> Integers;
    min_i32 = _mm512_min_epi32(a: Integers, b: Integers) -> Integers;
    max_i32 = _mm512_max_epi32(a: Integers, b: Integers) -> Integers;
    low_u8 = _mm512_unpacklo_epi8(a: Integers, b: Integers) -> Integers;
    high_u8 = _mm512_unpackhi_epi8(a: Integers, b: Integers) -> Integers;
    low_u16 = _mm512_unpacklo_epi16(a: Integers, b: Integers) -> Integers;
    high_u16 = _mm512_unpackhi_epi16(a: Integers, b: Integers) -> Integers;
    low_u64 = _mm512_unpacklo_epi64(a: Integers, b: Integers) -> Integers;
    high_u64 = _mm512_unpackhi_epi64(a: Integers, b: Integers) -> Integers;
    pack_u16 = _mm512_packus_epi16(a: Integers, b: Integers) -> Integers;
    shuffle_u8 = _mm512_shuffle_epi8(a: Integers, order: Integers) -> Integers;
    invert = _mm512_andnot_si512(a: Integers, b: Integers) -> Integers;
    zero = _mm512_setzero_si512() -> Integers;
    splat_f32 = _mm512_set1_ps(value: f32) -> Floats;
    add_f32 = _mm512_add_ps(a: Floats, b: Floats) -> Floats;
    sub_f32 = _mm512_sub_ps(a: Floats, b: Floats) -> Floats;
    multiply_f32 = _mm512_mul_ps(a: Floats, b: Floats) -> Floats;
    divide_f32 = _mm512_div_ps(a: Floats, b: Floats) -> Floats;
    sqrt_f32 = _mm512_sqrt_ps(a: Floats) -> Floats;
    size_f32 = _mm512_abs_ps(a: Floats) -> Floats;
    both = _kand_mask16(a: Mask, b: Mask) -> Mask;
    to_f32 = _mm512_cvtepi32_ps(a: Integers) -> Floats;
}

#[cfg(not(miri))]
mod others {
    use super::*;

    #[inline]
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn multiply_high_u16(a: Integers, b: Integers) -> Integers {
        _mm512_mulhi_epu16(a, b)
    }

    /// Whether `a` is below `b`; not for NaN.
    #[inline]
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn is_less(a: Floats, b: Floats) -> Mask {
        _mm512_cmp_ps_mask::<_CMP_LT_OQ>(a, b)
    }

    #[inline]
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn is_at_most(a: Floats, b: Floats) -> Mask {
        _mm512_cmp_ps_mask::<_CMP_LE_OQ>(a, b)
    }

    #[inline]
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn is_equal(a: Floats, b: Floats) -> Mask {
        _mm512_cmp_ps_mask::<_CMP_EQ_OQ>(a, b)
    }

    /// The largest whole numbers that are not above the items.
    #[inline]
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn floor_f32(a: Floats) -> Floats {
        _mm512_roundscale_ps::<{ _MM_FROUND_TO_NEG_INF | _MM_FROUND_NO_EXC }>(a)
    }

    #[inline]
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn truncate_f32(a: Floats) -> Integers {
        _mm512_cvttps_epi32(a)
    }
}

/// The six operations whose instructions Miri does not know, in another way, so that `cargo xtask test --miri --avx512` can run all
/// the others.
#[cfg(miri)]
mod others {
    use super::*;

    memory!("avx512f,avx512bw,avx512vl": load, store, [f32; 16], __m512, _mm512_loadu_ps, _mm512_storeu_ps);

    /// The even items in one product and the odd ones in another, each of 32 bits.
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn multiply_high_u16(a: Integers, b: Integers) -> Integers {
        let low = _mm512_set1_epi32(0xFFFF);
        let even = _mm512_mullo_epi32(_mm512_and_si512(a, low), _mm512_and_si512(b, low));
        let odd = _mm512_mullo_epi32(_mm512_srli_epi32::<16>(a), _mm512_srli_epi32::<16>(b));
        _mm512_or_si512(_mm512_srli_epi32::<16>(even), _mm512_andnot_si512(low, odd))
    }

    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    fn items(a: Floats) -> [f32; LANES] {
        let mut items = [0.0; LANES];
        store(&mut items, a);
        items
    }

    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    fn compare(a: Floats, b: Floats, is_true: fn(&f32, &f32) -> bool) -> Mask {
        let pairs = items(a).into_iter().zip(items(b)).enumerate();
        pairs.fold(0, |mask, (index, (a, b))| {
            mask | (Mask::from(is_true(&a, &b)) << index)
        })
    }

    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn is_less(a: Floats, b: Floats) -> Mask {
        compare(a, b, f32::lt)
    }

    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn is_at_most(a: Floats, b: Floats) -> Mask {
        compare(a, b, f32::le)
    }

    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn is_equal(a: Floats, b: Floats) -> Mask {
        compare(a, b, f32::eq)
    }

    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn floor_f32(a: Floats) -> Floats {
        load(&items(a).map(f32::floor))
    }

    /// The smallest number for what does not fit, as the instruction gives.
    #[target_feature(enable = "avx512f,avx512bw,avx512vl")]
    pub(in crate::x86) fn truncate_f32(a: Floats) -> Integers {
        let fits = |a: &f32| (-2_147_483_648.0..2_147_483_648.0).contains(a);
        let whole = items(a).map(|a| if fits(&a) { a as i32 } else { i32::MIN });
        load_u32(&whole.map(i32::cast_unsigned))
    }
}

pub(super) use others::{
    floor_f32, is_at_most, is_equal, is_less, multiply_high_u16, truncate_f32,
};

/// The items of `a` where the mask is set, else those of `b`.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn select(mask: Mask, a: Floats, b: Floats) -> Floats {
    _mm512_mask_blend_ps(mask, b, a)
}

/// The items of `a` where the mask is not set, else 0.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn unless(mask: Mask, a: Floats) -> Floats {
    _mm512_maskz_mov_ps(_knot_mask16(mask), a)
}

/// The lower of two items, and `b` when one of them is NaN, as the instruction does that the compiler makes of this.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn min_f32(a: Floats, b: Floats) -> Floats {
    select(is_less(a, b), a, b)
}

#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn shift_right_u16<const BITS: Shift>(a: Integers) -> Integers {
    _mm512_srli_epi16::<BITS>(a)
}

#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn shift_right_u32<const BITS: Shift>(a: Integers) -> Integers {
    _mm512_srli_epi32::<BITS>(a)
}

#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn shift_right_i32<const BITS: Shift>(a: Integers) -> Integers {
    _mm512_srai_epi32::<BITS>(a)
}

/// The last of each four items of 32 bits, four times.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn last_u32(a: Integers) -> Integers {
    _mm512_shuffle_epi32::<0xFF>(a)
}

/// An order of bytes for [`shuffle_u8`], or 16 other bytes for each quarter of a register.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn halves(values: &[u8; 16]) -> Integers {
    _mm512_broadcast_i32x4(load_16(values))
}

/// Four items, each of them for a quarter of a register.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
fn quarters(items: __m128i) -> Integers {
    let order = _mm512_setr_epi32(0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3);
    _mm512_permutexvar_epi32(order, _mm512_castsi128_si512(items))
}

/// A value for all channels of each pixel.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn each_i32([first, second, third, fourth]: [i32; WIDE]) -> Integers {
    quarters(_mm_setr_epi32(first, second, third, fourth))
}

/// A value for all channels of each pixel.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn each_f32([first, second, third, fourth]: [f32; WIDE]) -> Floats {
    let items = _mm_setr_ps(first, second, third, fourth);
    _mm512_castsi512_ps(quarters(_mm_castps_si128(items)))
}

/// Each byte in the lowest bits of an item of 32 bits.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn widen_u8(values: [u8; LANES]) -> Integers {
    _mm512_cvtepu8_epi32(load_16(&values))
}

/// Pixels whose channels are items of 32 bits below 256.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn narrow_pixels(channels: Integers) -> [[u8; 4]; WIDE] {
    let mut bytes = [0; 16];
    store_16(&mut bytes, _mm512_cvtepi32_epi8(channels));
    let [first, second, third, fourth] = *bytes.as_chunks::<4>().0 else {
        return Default::default();
    };
    [first, second, third, fourth]
}

pub(super) use super::sse41::bytes_of;

/// 16 bytes for each quarter of a register.
#[inline]
#[target_feature(enable = "avx512f,avx512bw,avx512vl")]
pub(super) fn join([first, second, third, fourth]: [&[u8; 16]; WIDE]) -> Integers {
    let lower = _mm256_set_m128i(load_16(second), load_16(first));
    let upper = _mm256_set_m128i(load_16(fourth), load_16(third));
    _mm512_inserti64x4::<1>(_mm512_castsi256_si512(lower), upper)
}

mod blend {
    blend_kernels!("avx512f,avx512bw,avx512vl");
}
mod blur {
    blur_kernels!("avx512f,avx512bw,avx512vl");
}
mod composite {
    composite_kernels!("avx512f,avx512bw,avx512vl");
}
mod gradient {
    gradient_kernels!("avx512f,avx512bw,avx512vl");
}
mod mask {
    mask_kernels!("avx512f,avx512bw,avx512vl");
}
mod sample {
    sample_kernels!("avx512f,avx512bw,avx512vl");
}

table!(crate::Level::Avx512);
