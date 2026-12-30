//! The symbol files of a release (spec 26 FR-NAT-215, spec 02 FR-PLT-035, T26.16.04).
//!
//! They are published on their own, under the RID and the build ID that ties them to the library: the GUID and age of the PDB on Windows, the build
//! ID of ELF and `LC_UUID` of Mach-O.

use std::path::{Path, PathBuf};

use crate::elf;
use crate::exports::{self, Format};
use crate::rids::{Rid, System};

/// The name of the symbol file that belongs to the library of `rid`; a static library has none.
#[must_use]
pub fn file_of(rid: &Rid) -> Option<String> {
    if rid.is_static() {
        return None;
    }
    Some(match rid.system() {
        System::Windows => rid.artifact.replace(".dll", ".pdb"),
        System::MacOs => format!("{}.dSYM", rid.artifact),
        _ => format!("{}.debug", rid.artifact),
    })
}

/// `LC_UUID` of a Mach-O file for a 64-bit processor.
fn uuid(data: &[u8]) -> Option<String> {
    const HEADER_BYTES: usize = 32;
    const LC_UUID: u32 = 0x1b;
    let number = |offset: usize| {
        let bytes = data.get(offset..offset.checked_add(4)?)?;
        Some(u32::from_le_bytes(bytes.try_into().ok()?))
    };
    if number(0)? != 0xfeed_facf {
        return None;
    }
    let mut command = HEADER_BYTES;
    for _ in 0..number(16)? {
        if number(command)? == LC_UUID {
            let bytes = data.get(command.checked_add(8)?..command.checked_add(24)?)?;
            return Some(bytes.iter().map(|byte| format!("{byte:02X}")).collect());
        }
        command = command.checked_add(usize::try_from(number(command.checked_add(4)?)?).ok()?)?;
    }
    None
}

/// The build ID of a library or of an ELF or Mach-O symbol file.
///
/// # Errors
///
/// Returns a message when the file has none.
pub fn build_id(data: &[u8]) -> Result<String, String> {
    match exports::detect_format(data) {
        Some(Format::Pe) => exports::pdb_id(data),
        Some(Format::Elf) => elf::read(data)?
            .build_id
            .ok_or_else(|| "it has no build ID".to_owned()),
        Some(Format::MachO) => uuid(data).ok_or_else(|| "it has no LC_UUID".to_owned()),
        None => Err("it is no PE, ELF or Mach-O file".to_owned()),
    }
}

/// The file in which a debugger finds the ID of the symbols: for a `.dSYM` folder the one inside. A PDB has a format of its own, whose ID is not read.
fn file_with_id(rid: &Rid, symbols: &Path) -> Option<PathBuf> {
    match rid.system() {
        System::Windows => None,
        System::MacOs => Some(
            symbols
                .join("Contents")
                .join("Resources")
                .join("DWARF")
                .join(rid.artifact),
        ),
        _ => Some(symbols.to_path_buf()),
    }
}

/// The build ID of the library of `rid` in `folder`, after a check that its symbol file has the same.
///
/// # Errors
///
/// Returns a message when a file has no ID or the two differ.
pub fn check(rid: &Rid, folder: &Path, symbols: &Path) -> Result<String, String> {
    let read = |path: &Path| {
        let data = std::fs::read(path).map_err(|error| format!("{}: {error}", path.display()))?;
        build_id(&data).map_err(|error| format!("{}: {error}", path.display()))
    };
    let id = read(&folder.join(rid.artifact))?;
    if let Some(path) = file_with_id(rid, symbols) {
        let found = read(&path)?;
        if found != id {
            return Err(format!(
                "{}: the library has the build ID {id} and its symbol file {found} (FR-PLT-035)",
                rid.rid
            ));
        }
    }
    Ok(id)
}

/// Files with a build ID and nothing else.
#[cfg(test)]
pub mod fixtures {
    /// A header with one command before the ID.
    pub fn macho(id: u8) -> Vec<u8> {
        let mut data = vec![0; 32];
        data[..4].copy_from_slice(&0xfeed_facf_u32.to_le_bytes());
        data[16..20].copy_from_slice(&2_u32.to_le_bytes());
        for (command, bytes) in [(0x19_u32, vec![0; 8]), (0x1b, vec![id; 16])] {
            let length = u32::try_from(bytes.len() + 8).unwrap();
            data.extend(command.to_le_bytes());
            data.extend(length.to_le_bytes());
            data.extend(bytes);
        }
        data
    }

    /// An image for x64 with one section, whose debug directory names a PDB.
    pub fn pe() -> Vec<u8> {
        let mut data = vec![0; 0x400];
        let mut put = |offset: usize, bytes: &[u8]| {
            data[offset..offset + bytes.len()].copy_from_slice(bytes);
        };
        put(0, b"MZ");
        put(0x3c, &0x40_u32.to_le_bytes());
        put(0x40, b"PE\0\0");
        put(0x46, &1_u16.to_le_bytes());
        put(0x54, &240_u16.to_le_bytes());
        put(0x58, &0x20b_u16.to_le_bytes());
        put(0x58 + 108, &16_u32.to_le_bytes());
        // The debug directory at the address 0x1000 with one entry.
        put(0x58 + 112 + 48, &0x1000_u32.to_le_bytes());
        put(0x58 + 112 + 52, &28_u32.to_le_bytes());
        let section = 0x58 + 240;
        put(section + 8, &0x200_u32.to_le_bytes());
        put(section + 12, &0x1000_u32.to_le_bytes());
        put(section + 16, &0x200_u32.to_le_bytes());
        put(section + 20, &0x200_u32.to_le_bytes());
        put(0x200 + 12, &2_u32.to_le_bytes());
        put(0x200 + 24, &0x300_u32.to_le_bytes());
        put(0x300, b"RSDS");
        put(0x304, &(1..=16).collect::<Vec<u8>>());
        put(0x314, &10_u32.to_le_bytes());
        data
    }

    /// An object for x64 with one segment, a note with the build ID.
    pub fn elf(id: u8) -> Vec<u8> {
        let mut data = vec![0; 64 + 56];
        let mut put = |offset: usize, bytes: &[u8]| {
            data[offset..offset + bytes.len()].copy_from_slice(bytes);
        };
        put(0, b"\x7fELF\x02\x01\x01");
        put(32, &64_u64.to_le_bytes());
        put(54, &56_u16.to_le_bytes());
        put(56, &1_u16.to_le_bytes());
        // PT_NOTE.
        put(64, &4_u32.to_le_bytes());
        put(64 + 8, &120_u64.to_le_bytes());
        put(64 + 32, &36_u64.to_le_bytes());
        put(64 + 48, &4_u64.to_le_bytes());
        for number in [4_u32, 20, 3] {
            data.extend(number.to_le_bytes());
        }
        data.extend(b"GNU\0");
        data.extend([id; 20]);
        data
    }
}

#[cfg(test)]
mod tests {
    use super::fixtures::{elf, macho, pe};
    use super::*;

    #[test]
    fn the_ids_are_those_of_the_debuggers() {
        assert_eq!(build_id(&macho(0xab)), Ok("AB".repeat(16)));
        assert_eq!(
            build_id(&pe()),
            Ok("0403020106050807090A0B0C0D0E0F10A".to_owned())
        );
        assert_eq!(build_id(&elf(5)), Ok("05".repeat(20)));
        assert!(build_id(b"text").is_err());
        assert!(build_id(&macho(1)[..40]).is_err());
        let mut without = pe();
        without[0x300] = b'X';
        assert!(build_id(&without).is_err());
    }
}
