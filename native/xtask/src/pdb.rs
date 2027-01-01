//! Takes what belongs to one build on one machine out of a program database, so that two builds write the same file (FR-NAT-213).
//!
//! `/Brepro` makes the library reproducible and says nothing about its symbol file. The linker of Microsoft writes into that one, with full
//! paths, every object file and library it was given, the file of the exports, its folder, its output and its whole command line. No option
//! changes this, and one part of these paths, the folder `rustcXXXXXX` of rustc for temporary files, has another name in every build.
//! [`clean`] gives the paths the names that `--remap-path-prefix` gives them everywhere else.
//!
//! A name of another length moves what follows it, so the file is written anew: the table of the names with everything that points into it, the
//! symbols of the modules, the list of the modules and of their files. The numbers of the streams and pages, which the linker gives in the order
//! in which it finished a part, follow from the content then, and pages that nothing uses are gone. Functions, types, lines and the GUID that ties
//! the file to its library stay as they are. The format is described by LLVM (<https://llvm.org/docs/PDB/>) and by the sources that Microsoft
//! published (<https://github.com/microsoft/microsoft-pdb>).
//!
//! The visualizers that rustc hands to the linker keep their names, because the stream of each has the name too. They lie below `RUSTUP_HOME`.

use std::collections::{BTreeMap, BTreeSet};
use std::path::PathBuf;

/// A value, or what is wrong with the file.
type Read<T> = Result<T, String>;

/// Folders and what they are called instead.
pub type Folders<'a> = [(PathBuf, &'a str)];

/// Where each name was in a table, or each symbol in a module, and where it is now.
type Moved = BTreeMap<usize, usize>;

const MAGIC: &[u8; 32] = b"Microsoft C/C++ MSF 7.00\r\n\x1aDS\0\0\0";

/// What the name of a folder of rustc for temporary files begins with.
const TEMPORARY: &[u8] = b"rustc";

/// The size of a stream that does not exist.
const NO_SIZE: u32 = u32::MAX;

/// The number that stands for no stream.
const NO_STREAM: u16 = u16::MAX;

// The streams with a number of their own.
const OLD_DIRECTORY: usize = 0;
const INFO: usize = 1;
const TYPES: usize = 2;
const DEBUG: usize = 3;
const IDS: usize = 4;
const FIRST_FREE: usize = 5;

const S_OBJNAME: u16 = 0x1101;
const S_ENVBLOCK: u16 = 0x113d;
const S_DEFRANGE: u16 = 0x113f;
const S_DEFRANGE_SUBFIELD: u16 = 0x1140;
const S_FILESTATIC: u16 = 0x1153;

/// The symbols with a block of others below them: `with`, blocks, separated code and inlined calls. They hold the places of the symbol around
/// them and of their end, and thunks and functions also that of the next one.
const BLOCKS: [u16; 5] = [0x1103, 0x1104, 0x1132, 0x114d, 0x115d];
const FUNCTIONS: [u16; 7] = [0x1102, 0x110f, 0x1110, 0x1146, 0x1147, 0x1155, 0x1156];

/// The global symbols that hold the place of one in a module.
const REFERENCES: core::ops::RangeInclusive<u16> = 0x1125..=0x1129;

const LF_UDT_MOD_SRC_LINE: u16 = 0x1607;

const FILE_CHECKSUMS: usize = 0xf4;
const CROSS_SCOPE_IMPORTS: usize = 0xf7;

fn part(data: &[u8], at: usize, length: usize) -> Read<&[u8]> {
    at.checked_add(length)
        .and_then(|end| data.get(at..end))
        .ok_or_else(|| format!("a part of the PDB ends before its offset {at:#x}"))
}

fn rest(data: &[u8], at: usize) -> Read<&[u8]> {
    part(data, at, data.len().saturating_sub(at))
}

fn short(data: &[u8], at: usize) -> Read<u16> {
    let bytes = part(data, at, 2)?;
    Ok(bytes
        .iter()
        .rev()
        .fold(0, |value, &byte| (value << 8) | u16::from(byte)))
}

fn long(data: &[u8], at: usize) -> Read<usize> {
    let bytes = part(data, at, 4)?;
    Ok(bytes
        .iter()
        .rev()
        .fold(0, |value, &byte| (value << 8) | usize::from(byte)))
}

/// The bytes before the next zero.
fn text(data: &[u8], at: usize) -> Read<&[u8]> {
    let tail = rest(data, at)?;
    let end = tail
        .iter()
        .position(|&byte| byte == 0)
        .ok_or_else(|| format!("the text at the offset {at:#x} of a part of the PDB has no end"))?;
    part(tail, 0, end)
}

fn put(data: &mut [u8], at: usize, bytes: &[u8]) -> Read<()> {
    at.checked_add(bytes.len())
        .and_then(|end| data.get_mut(at..end))
        .ok_or_else(|| format!("a part of the PDB ends before its offset {at:#x}"))?
        .copy_from_slice(bytes);
    Ok(())
}

fn four(number: usize) -> Read<[u8; 4]> {
    u32::try_from(number)
        .map(u32::to_le_bytes)
        .map_err(|_| format!("{number} is too large for a PDB"))
}

/// Zeros up to a multiple of four.
fn align(data: &mut Vec<u8>) {
    data.resize(data.len().next_multiple_of(4), 0);
}

const fn is_slash(byte: u8) -> bool {
    matches!(byte, b'/' | b'\\')
}

/// Replaces every path that begins with `folder`. Windows takes both slashes and does not tell capitals from small letters.
fn rename(text: &[u8], folder: &[u8], name: &[u8]) -> Vec<u8> {
    let begins = |tail: &[u8]| {
        tail.len() >= folder.len()
            && tail.iter().zip(folder).all(|(&a, &b)| {
                a.eq_ignore_ascii_case(&b) || (is_slash(a) && is_slash(b))
            })
            // `native-old` is not below `native`.
            && tail
                .get(folder.len())
                .is_none_or(|&next| !next.is_ascii_alphanumeric() && !b"-_.".contains(&next))
    };
    let (mut renamed, mut tail) = (Vec::with_capacity(text.len()), text);
    while let Some((&first, others)) = tail.split_first() {
        if !folder.is_empty() && begins(tail) {
            renamed.extend_from_slice(name);
            tail = tail.get(folder.len()..).unwrap_or_default();
        } else {
            renamed.push(first);
            tail = others;
        }
    }
    renamed
}

/// What follows the name of the folder that rustc makes for its temporary files, `rustc` and six random characters, when `tail` begins with it.
fn after_random_name(tail: &[u8]) -> Option<&[u8]> {
    let (_, name) = tail.split_first().filter(|(first, _)| is_slash(**first))?;
    let (random, after) = name.strip_prefix(TEMPORARY)?.split_at_checked(6)?;
    let is_folder = random.iter().all(u8::is_ascii_alphanumeric)
        && after.first().is_some_and(|&next| is_slash(next));
    is_folder.then_some(after)
}

/// Takes the random characters from the name of the folder of rustc for temporary files.
fn without_random_name(text: &[u8]) -> Vec<u8> {
    let (mut cleaned, mut tail) = (Vec::with_capacity(text.len()), text);
    while let Some((&first, others)) = tail.split_first() {
        cleaned.push(first);
        tail = match after_random_name(tail) {
            Some(after) => {
                cleaned.extend_from_slice(TEMPORARY);
                after
            }
            None => others,
        };
    }
    cleaned
}

/// A text without the paths of the machine.
fn cleaned(text: &[u8], folders: &Folders) -> Vec<u8> {
    let renamed = folders.iter().fold(text.to_vec(), |text, (folder, name)| {
        rename(&text, folder.to_string_lossy().as_bytes(), name.as_bytes())
    });
    without_random_name(&renamed)
}

/// The streams of a file in the container of a PDB ("multi-stream file").
struct Streams {
    page: usize,
    /// `None` for one that does not exist, which is not the same as an empty one.
    all: Vec<Option<Vec<u8>>>,
}

impl Streams {
    fn read(data: &[u8]) -> Read<Self> {
        if !data.starts_with(MAGIC) {
            return Err("it is no PDB of the linker of Microsoft".into());
        }
        let page = long(data, 32)?;
        if !matches!(page, 512 | 1024 | 2048 | 4096 | 8192 | 16384 | 32768) {
            return Err(format!("{page} is no size of a page"));
        }
        let gather = |numbers: &[u8], length: usize| -> Read<Vec<u8>> {
            if length > data.len() {
                return Err("a stream is longer than the PDB".into());
            }
            let mut all = Vec::with_capacity(length);
            for index in 0..length.div_ceil(page) {
                let number = long(numbers, index.saturating_mul(4))?;
                let used = page.min(length.saturating_sub(all.len()));
                all.extend_from_slice(part(data, number.saturating_mul(page), used)?);
            }
            Ok(all)
        };
        let map = rest(data, long(data, 52)?.saturating_mul(page))?;
        let directory = gather(map, long(data, 44)?)?;
        let count = long(&directory, 0)?;
        let mut numbers = rest(&directory, count.saturating_add(1).saturating_mul(4))?;
        let mut all = Vec::new();
        for index in 1..=count {
            let size = long(&directory, index.saturating_mul(4))?;
            if u32::try_from(size) == Ok(NO_SIZE) {
                all.push(None);
                continue;
            }
            all.push(Some(gather(numbers, size)?));
            numbers = rest(numbers, size.div_ceil(page).saturating_mul(4))?;
        }
        Ok(Self { page, all })
    }

    fn get(&self, number: usize) -> Read<&[u8]> {
        self.all
            .get(number)
            .and_then(Option::as_deref)
            .ok_or_else(|| format!("the PDB has no stream {number}"))
    }

    fn get_mut(&mut self, number: usize) -> Read<&mut Vec<u8>> {
        self.all
            .get_mut(number)
            .and_then(Option::as_mut)
            .ok_or_else(|| format!("the PDB has no stream {number}"))
    }

    /// The file: its head, the streams in their order without a gap, the directory, and the page that says where the directory is.
    fn write(&self) -> Read<Vec<u8>> {
        // The second and the third page of as many pages as a page has bytes say which pages are free. All are used here.
        let is_map = |number: usize| matches!(number % self.page, 1 | 2);
        let mut file = vec![0; self.page];
        let mut add = |bytes: &[u8]| -> Read<Vec<u8>> {
            let mut numbers = Vec::new();
            for content in bytes.chunks(self.page) {
                while is_map(file.len() / self.page) {
                    file.resize(file.len().saturating_add(self.page), 0xff);
                }
                numbers.extend(four(file.len() / self.page)?);
                file.extend_from_slice(content);
                file.resize(file.len().next_multiple_of(self.page), 0);
            }
            Ok(numbers)
        };

        let (mut sizes, mut pages) = (four(self.all.len())?.to_vec(), Vec::new());
        for stream in &self.all {
            match stream {
                Some(bytes) => {
                    sizes.extend(four(bytes.len())?);
                    pages.extend(add(bytes)?);
                }
                None => sizes.extend(NO_SIZE.to_le_bytes()),
            }
        }
        let directory = [sizes, pages].concat();
        let map = add(&directory)?;
        if map.len() > self.page {
            return Err("its directory is too large for a PDB".into());
        }
        let map = add(&map)?;

        let count = file.len() / self.page;
        for number in 0..count {
            let (at, bit) = (number / 8, number % 8);
            let first = (at / self.page).saturating_mul(self.page).saturating_add(1);
            for copy in [first, first.saturating_add(1)] {
                let at = copy
                    .saturating_mul(self.page)
                    .saturating_add(at % self.page);
                let byte = file
                    .get_mut(at)
                    .ok_or("the map of the free pages is incomplete")?;
                *byte &= !(1 << bit);
            }
        }
        let head = [
            MAGIC.as_slice(),
            &four(self.page)?,
            &four(1)?,
            &four(count)?,
            &four(directory.len())?,
            &four(0)?,
            &map,
        ]
        .concat();
        put(&mut file, 0, &head)?;
        Ok(file)
    }
}

/// The places of the entries of a hash table that begins at `at`, each a key of four bytes and a value, and the size of the table.
fn entries(data: &[u8], at: usize, value: usize) -> Read<(Vec<usize>, usize)> {
    let size = long(data, at.saturating_add(4))?;
    let mut place = at.saturating_add(8);
    let used = place.saturating_add(4);
    let words = long(data, place)?;
    // The bits of the places in use, and then those of the places that were.
    for _ in 0..2 {
        let count = long(data, place)?;
        place = place
            .saturating_add(4)
            .saturating_add(count.saturating_mul(4));
    }
    let mut found = Vec::new();
    for index in 0..size.min(words.saturating_mul(32)) {
        if long(data, used.saturating_add((index / 32).saturating_mul(4)))? >> (index % 32) & 1 == 1
        {
            part(data, place, value.saturating_add(4))?;
            found.push(place);
            place = place.saturating_add(4).saturating_add(value);
        }
    }
    Ok((found, size))
}

/// The names of the named streams, with the place of the number of each in the first stream.
fn named_streams(info: &[u8]) -> Read<Vec<(String, usize)>> {
    const NAMES: usize = 32;
    let size = long(info, 28)?;
    let names = part(info, NAMES, size)?;
    let (found, _) = entries(info, NAMES.saturating_add(size), 4)?;
    found
        .into_iter()
        .map(|place| {
            let name = text(names, long(info, place)?)?;
            Ok((
                String::from_utf8_lossy(name).into_owned(),
                place.saturating_add(4),
            ))
        })
        .collect()
}

fn named_stream(info: &[u8], name: &str) -> Read<Option<usize>> {
    named_streams(info)?
        .iter()
        .find(|(found, _)| found == name)
        .map(|&(_, place)| long(info, place))
        .transpose()
}

/// Writes the texts at `offsets` one after the other, cleaned unless they are in `kept`.
fn gather(
    texts: &[u8],
    offsets: &BTreeSet<usize>,
    kept: &BTreeSet<usize>,
    folders: &Folders,
) -> Read<(Vec<u8>, Moved)> {
    let (mut all, mut moved) = (Vec::with_capacity(texts.len()), Moved::new());
    for &offset in offsets {
        let old = text(texts, offset)?;
        moved.insert(offset, all.len());
        if kept.contains(&offset) {
            all.extend_from_slice(old);
        } else {
            all.extend(cleaned(old, folders));
        }
        all.push(0);
    }
    Ok((all, moved))
}

fn new_place(moved: &Moved, old: usize) -> Read<[u8; 4]> {
    moved
        .get(&old)
        .ok_or_else(|| {
            format!("nothing begins at the offset {old:#x} that a part of the PDB names")
        })
        .and_then(|&new| four(new))
}

/// Changes the offset that is at `at`.
fn follow(data: &mut [u8], at: usize, moved: &Moved) -> Read<()> {
    let new = new_place(moved, long(data, at)?)?;
    put(data, at, &new)
}

/// The hash of a name in a table of the first version.
fn hash(name: &[u8]) -> u32 {
    let (words, tail) = name.as_chunks::<4>();
    let mut value = words
        .iter()
        .fold(0, |value, word| value ^ u32::from_le_bytes(*word));
    let (pairs, last) = tail.as_chunks::<2>();
    for pair in pairs {
        value ^= u32::from(u16::from_le_bytes(*pair));
    }
    for &byte in last {
        value ^= u32::from(byte);
    }
    value |= 0x2020_2020;
    value ^= value >> 11;
    value ^ (value >> 16)
}

/// The first free place from `hash` on.
fn free_place<T>(places: &mut [Option<T>], hash: u32) -> Read<&mut Option<T>> {
    let start = usize::try_from(hash)
        .ok()
        .and_then(|hash| hash.checked_rem(places.len()))
        .ok_or("a hash table of the PDB has no place")?;
    let index = (start..places.len())
        .chain(0..start)
        .find(|&index| places.get(index).is_some_and(Option::is_none));
    index
        .and_then(|index| places.get_mut(index))
        .ok_or_else(|| "a hash table of the PDB is full".into())
}

/// Cleans a table of names: the names, and the hash table that finds them.
fn clean_names(table: &[u8], kept: &BTreeSet<usize>, folders: &Folders) -> Read<(Vec<u8>, Moved)> {
    const HEAD: usize = 12;
    if (long(table, 0)?, long(table, 4)?) != (0xeffe_effe, 1) {
        return Err("a table of names has an unknown version".into());
    }
    let size = long(table, 8)?;
    let texts = part(table, HEAD, size)?;
    let places = HEAD.saturating_add(size);
    let count = long(table, places)?;
    // Zero stands for a free place, and for the empty name, which no hash table has.
    let mut offsets = BTreeSet::from([0]);
    for index in 1..=count {
        offsets.insert(long(table, places.saturating_add(index.saturating_mul(4)))?);
    }
    let used = part(
        table,
        places
            .saturating_add(4)
            .saturating_add(count.saturating_mul(4)),
        4,
    )?;

    let (names, moved) = gather(texts, &offsets, kept, folders)?;
    let mut found = vec![None; count];
    for &offset in moved.values().filter(|&&offset| offset != 0) {
        *free_place(&mut found, hash(text(&names, offset)?))? = Some(offset);
    }
    let mut all = part(table, 0, 8)?.to_vec();
    all.extend(four(names.len())?);
    all.extend(names);
    all.extend(four(count)?);
    for place in found {
        all.extend(four(place.unwrap_or_default())?);
    }
    all.extend_from_slice(used);
    Ok((all, moved))
}

/// The list of the source files that are inside the PDB, which are the visualizers.
struct Embedded<'a> {
    list: &'a [u8],
    places: Vec<usize>,
    size: usize,
}

impl<'a> Embedded<'a> {
    const HEAD: usize = 64;
    const VALUE: usize = 40;
    /// The key, and the names of the file, the object file and the stream, in an entry.
    const NAMES: [usize; 4] = [0, 20, 24, 28];

    fn read(list: &'a [u8]) -> Read<Self> {
        let (places, size) = entries(list, Self::HEAD, Self::VALUE)?;
        // Its hash has 16 bits.
        if size > 0x1_0000 {
            return Err("the list of the source files inside is damaged".into());
        }
        Ok(Self { list, places, size })
    }

    /// The offsets of the names that must stay.
    fn names(&self) -> Read<BTreeSet<usize>> {
        self.places
            .iter()
            .flat_map(|place| Self::NAMES.map(|name| place.saturating_add(name)))
            .map(|place| long(self.list, place))
            .collect()
    }

    /// The list with the new offsets. Its hash table is made anew, because the hash of an entry is its offset.
    fn write(&self, moved: &Moved) -> Read<Vec<u8>> {
        let mut entries = BTreeMap::new();
        for &place in &self.places {
            let mut entry = part(self.list, place, Self::VALUE.saturating_add(4))?.to_vec();
            for name in Self::NAMES {
                follow(&mut entry, name, moved)?;
            }
            entries.insert(long(&entry, 0)?, entry);
        }
        // Of two entries that want one place the first gets it. The order of the table of the linker depends on the lengths of its paths.
        let mut found = vec![None; self.size];
        for entry in entries.into_values() {
            // The debuggers take 16 bits of it.
            let hash = u32::from(short(&entry, 0)?);
            *free_place(&mut found, hash)? = Some(entry);
        }
        let mut used: Vec<u32> = found
            .chunks(32)
            .map(|places| {
                places.iter().rev().fold(0, |bits, place| {
                    (bits << 1) | u32::from(Option::is_some(place))
                })
            })
            .collect();
        while used.last() == Some(&0) {
            used.pop();
        }

        let mut all = part(self.list, 0, Self::HEAD)?.to_vec();
        // The time of the build.
        put(&mut all, 8, &[0; 8])?;
        all.extend(four(self.places.len())?);
        all.extend(four(self.size)?);
        all.extend(four(used.len())?);
        all.extend(used.iter().flat_map(|bits| bits.to_le_bytes()));
        all.extend(four(0)?);
        all.extend(found.into_iter().flatten().flatten());
        let length = all.len();
        put(&mut all, 4, &four(length)?)?;
        Ok(all)
    }
}

/// Cleans the symbols of a module, and says where each is now. Those of the linker and of files without debug information have paths; the
/// symbols of rustc are clean.
fn clean_symbols(symbols: &[u8], moved: &Moved, folders: &Folders) -> Read<(Vec<u8>, Moved)> {
    let mut all = Vec::with_capacity(symbols.len());
    let mut places = Moved::new();
    // A signature comes first.
    let mut at = symbols.len().min(4);
    all.extend_from_slice(part(symbols, 0, at)?);
    while at < symbols.len() {
        let length = usize::from(short(symbols, at)?).saturating_add(2);
        let mut symbol = part(symbols, at, length)?.to_vec();
        match short(&symbol, 2)? {
            S_OBJNAME => clean_texts(&mut symbol, 8, false, folders)?,
            S_ENVBLOCK => clean_texts(&mut symbol, 5, true, folders)?,
            S_FILESTATIC => follow(&mut symbol, 8, moved)?,
            S_DEFRANGE | S_DEFRANGE_SUBFIELD => follow(&mut symbol, 4, moved)?,
            _ => {}
        }
        places.insert(at, all.len());
        all.extend(symbol);
        at = at.saturating_add(length);
    }
    if all.len() != symbols.len() {
        for &at in places.values() {
            let kind = short(&all, at.saturating_add(2))?;
            let count = if FUNCTIONS.contains(&kind) {
                3
            } else if BLOCKS.contains(&kind) {
                2
            } else {
                0
            };
            for index in 1..=count {
                let place = at.saturating_add(4 * index);
                if long(&all, place)? != 0 {
                    follow(&mut all, place, &places)?;
                }
            }
        }
    }
    Ok((all, places))
}

/// Changes the places of symbols of the modules in the global symbols. `modules` has them for each module, in the order of the list.
fn move_references(symbols: &mut [u8], modules: &[Moved]) -> Read<()> {
    let mut at: usize = 0;
    while at < symbols.len() {
        if REFERENCES.contains(&short(symbols, at.saturating_add(2))?) {
            let module = usize::from(short(symbols, at.saturating_add(12))?);
            let places = module.checked_sub(1).and_then(|index| modules.get(index));
            let places = places.ok_or_else(|| format!("the PDB has no module {module}"))?;
            follow(symbols, at.saturating_add(8), places)?;
        }
        at = at
            .saturating_add(usize::from(short(symbols, at)?))
            .saturating_add(2);
    }
    Ok(())
}

/// Cleans the text of a symbol, or all of them up to an empty one, and sets the length of the symbol.
fn clean_texts(symbol: &mut Vec<u8>, at: usize, has_many: bool, folders: &Folders) -> Read<()> {
    let mut all = part(symbol, 0, at)?.to_vec();
    let mut place = at;
    loop {
        let old = text(symbol, place)?;
        all.extend(cleaned(old, folders));
        all.push(0);
        if !has_many || old.is_empty() {
            break;
        }
        place = place.saturating_add(old.len()).saturating_add(1);
    }
    align(&mut all);
    let length = u16::try_from(all.len().saturating_sub(2))
        .map_err(|_| "a symbol becomes too long".to_owned())?;
    put(&mut all, 0, &length.to_le_bytes())?;
    *symbol = all;
    Ok(())
}

/// Changes the offsets of names in the lines of a module.
fn move_lines(lines: &mut [u8], moved: &Moved) -> Read<()> {
    let mut at: usize = 0;
    while at < lines.len() {
        let kind = long(lines, at)?;
        let mut place = at.saturating_add(8);
        let end = place.saturating_add(long(lines, at.saturating_add(4))?);
        while place < end && matches!(kind, FILE_CHECKSUMS | CROSS_SCOPE_IMPORTS) {
            follow(lines, place, moved)?;
            let more = place.saturating_add(4);
            place = if kind == FILE_CHECKSUMS {
                // The size of the checksum, its kind and its bytes.
                let size = part(lines, more, 1)?.first().copied().map(usize::from);
                more.saturating_add(2)
                    .saturating_add(size.unwrap_or_default())
                    .next_multiple_of(4)
            } else {
                more.saturating_add(4)
                    .saturating_add(long(lines, more)?.saturating_mul(4))
            };
        }
        at = end.next_multiple_of(4);
    }
    Ok(())
}

/// Changes the offsets of names in the records that say where a type stands.
fn move_types(types: &mut [u8], moved: &Moved) -> Read<()> {
    let mut at = long(types, 4)?;
    let end = at.saturating_add(long(types, 16)?);
    while at < end {
        if short(types, at.saturating_add(2))? == LF_UDT_MOD_SRC_LINE {
            follow(types, at.saturating_add(8), moved)?;
        }
        at = at
            .saturating_add(usize::from(short(types, at)?))
            .saturating_add(2);
    }
    Ok(())
}

/// Changes the offsets of names in the records that say how to walk the stack of a 32-bit processor: each has a program, which is a text.
fn move_frames(frames: &mut [u8], moved: &Moved) -> Read<()> {
    const SIZE: usize = 32;
    (0..frames.len())
        .step_by(SIZE)
        .try_for_each(|at| follow(frames, at.saturating_add(20), moved))
}

/// Cleans the names in the list of the source files of the modules.
fn clean_files(files: &[u8], folders: &Folders) -> Read<Vec<u8>> {
    let modules = usize::from(short(files, 0)?);
    let mut count: usize = 0;
    for module in 0..modules {
        let place = modules.saturating_add(module).saturating_mul(2);
        count = count.saturating_add(usize::from(short(files, place.saturating_add(4))?));
    }
    let first = modules.saturating_mul(4).saturating_add(4);
    let places: Vec<usize> = (0..count)
        .map(|index| first.saturating_add(index.saturating_mul(4)))
        .collect();
    let names = first.saturating_add(count.saturating_mul(4));
    let offsets = places
        .iter()
        .map(|&place| long(files, place))
        .collect::<Read<_>>()?;
    let (texts, moved) = gather(rest(files, names)?, &offsets, &BTreeSet::new(), folders)?;
    let mut all = part(files, 0, names)?.to_vec();
    for place in places {
        follow(&mut all, place, &moved)?;
    }
    all.extend(texts);
    align(&mut all);
    Ok(all)
}

/// The parts of the stream with the debug information.
struct DebugInfo {
    head: Vec<u8>,
    modules: Vec<u8>,
    /// What lies between the modules and the files, and between the files and the names of other PDBs.
    sections: Vec<u8>,
    files: Vec<u8>,
    servers: Vec<u8>,
    names: Vec<u8>,
    streams: Vec<u8>,
}

/// An entry in the list of the modules.
struct Module<'a> {
    head: &'a [u8],
    name: &'a [u8],
    library: &'a [u8],
}

impl DebugInfo {
    const HEAD: usize = 64;
    /// The place of the number of the stream with the global symbols.
    const GLOBALS: usize = 20;
    /// The place of the number of the stream with the frames, in the last part.
    const FRAMES: usize = 18;

    fn read(data: &[u8]) -> Read<Self> {
        let mut at = 0;
        let mut next = |size: usize| {
            let found = part(data, at, size)?.to_vec();
            at = at.saturating_add(size);
            Ok::<_, String>(found)
        };
        let head = next(Self::HEAD)?;
        let size = |place: usize| long(&head, place);
        Ok(Self {
            modules: next(size(24)?)?,
            sections: next(size(28)?.saturating_add(size(32)?))?,
            files: next(size(36)?)?,
            servers: next(size(40)?)?,
            names: next(size(52)?)?,
            streams: next(size(48)?)?,
            head,
        })
    }

    /// The modules, each with its place in the list.
    fn modules(&self) -> Read<Vec<(usize, Module<'_>)>> {
        let (mut all, mut at) = (Vec::new(), 0);
        while at < self.modules.len() {
            let names = at.saturating_add(Module::HEAD);
            let name = text(&self.modules, names)?;
            let library = text(
                &self.modules,
                names.saturating_add(name.len()).saturating_add(1),
            )?;
            all.push((
                at,
                Module {
                    head: part(&self.modules, at, Module::HEAD)?,
                    name,
                    library,
                },
            ));
            at = names
                .saturating_add(name.len())
                .saturating_add(library.len())
                .saturating_add(2)
                .next_multiple_of(4);
        }
        Ok(all)
    }

    fn write(mut self) -> Read<Vec<u8>> {
        for (place, part) in [(24, &self.modules), (36, &self.files), (52, &self.names)] {
            put(&mut self.head, place, &four(part.len())?)?;
        }
        Ok([
            self.head,
            self.modules,
            self.sections,
            self.files,
            self.servers,
            self.names,
            self.streams,
        ]
        .concat())
    }
}

impl Module<'_> {
    const HEAD: usize = 64;
    /// The place of the number of its stream.
    const STREAM: usize = 34;

    fn stream(&self) -> Read<Option<usize>> {
        let number = short(self.head, Self::STREAM)?;
        Ok((number != NO_STREAM).then_some(usize::from(number)))
    }

    /// Cleans the stream of the module. Returns the entry for the list and the places of the symbols.
    fn clean(
        &self,
        streams: &mut Streams,
        moved: &Moved,
        others: &Moved,
        folders: &Folders,
    ) -> Read<(Vec<u8>, Moved)> {
        let (mut entry, mut places) = (self.head.to_vec(), Moved::new());
        if let Some(number) = self.stream()? {
            let stream = streams.get_mut(number)?;
            let size = long(self.head, 36)?;
            let (symbols, new) = clean_symbols(part(stream, 0, size)?, moved, folders)?;
            places = new;
            // The lines in the old format, those in the new one, and what the symbols refer to.
            let mut tail = rest(stream, size)?.to_vec();
            let (old, new) = (long(self.head, 40)?, long(self.head, 44)?);
            let lines = old
                .checked_add(new)
                .and_then(|end| tail.get_mut(old..end))
                .ok_or("the lines of a module are not in its stream")?;
            move_lines(lines, moved)?;
            put(&mut entry, 36, &four(symbols.len())?)?;
            *stream = [symbols, tail].concat();
        }
        // The names of its source file and of its own PDB.
        for place in [56, 60] {
            if long(&entry, place)? != 0 {
                follow(&mut entry, place, others)?;
            }
        }
        for name in [self.name, self.library] {
            entry.extend(cleaned(name, folders));
            entry.push(0);
        }
        align(&mut entry);
        Ok((entry, places))
    }
}

/// Gives the streams the numbers that follow from what refers to them.
fn number_streams(streams: &mut Streams) -> Read<()> {
    // Every place that holds the number of a stream, as 16 bits.
    let mut places: Vec<(usize, usize)> =
        [(DEBUG, 12), (DEBUG, 16), (DEBUG, DebugInfo::GLOBALS)].to_vec();
    places.extend([(TYPES, 20), (TYPES, 22), (IDS, 20), (IDS, 22)]);
    places.extend(
        named_streams(streams.get(INFO)?)?
            .into_iter()
            .map(|(_, place)| (INFO, place)),
    );
    let debug = streams.get(DEBUG)?;
    let info = DebugInfo::read(debug)?;
    let first = debug.len().saturating_sub(info.streams.len());
    places.extend((first..debug.len()).step_by(2).map(|place| (DEBUG, place)));
    places.extend(info.modules()?.into_iter().map(|(place, _)| {
        let entry = DebugInfo::HEAD.saturating_add(place);
        (DEBUG, entry.saturating_add(Module::STREAM))
    }));

    let mut order: Vec<usize> = (0..FIRST_FREE).collect();
    let mut numbers = BTreeMap::new();
    let mut give = |old: usize| {
        if old >= FIRST_FREE && !numbers.contains_key(&old) {
            numbers.insert(old, order.len());
            order.push(old);
        }
    };
    for &(stream, place) in &places {
        let old = short(streams.get(stream)?, place)?;
        if old != NO_STREAM {
            give(usize::from(old));
        }
    }
    (FIRST_FREE..streams.all.len()).for_each(&mut give);

    for (stream, place) in places {
        let old = usize::from(short(streams.get(stream)?, place)?);
        if let Some(new) = numbers
            .get(&old)
            .filter(|_| old != usize::from(NO_STREAM))
            .and_then(|&new| u16::try_from(new).ok())
        {
            put(streams.get_mut(stream)?, place, &new.to_le_bytes())?;
        }
    }
    streams.all = order
        .into_iter()
        .map(|old| {
            streams
                .all
                .get_mut(old)
                .map(Option::take)
                .ok_or_else(|| format!("the PDB has no stream {old}"))
        })
        .collect::<Read<_>>()?;
    Ok(())
}

/// The PDB `data` with `folders` under their other names and without anything that only this build has.
///
/// # Errors
///
/// Returns what is wrong when the file is no PDB, is damaged, or has a path where one cannot be replaced.
pub fn clean(data: &[u8], folders: &Folders) -> Read<Vec<u8>> {
    let mut streams = Streams::read(data)?;
    let info = streams.get(INFO)?;
    let names = named_stream(info, "/names")?.ok_or("it has no table of names")?;
    let list = named_stream(info, "/src/headerblock")?
        .filter(|&number| streams.get(number).is_ok_and(|list| !list.is_empty()));

    let embedded = list
        .map(|number| Embedded::read(streams.get(number)?))
        .transpose()?;
    let kept = embedded.as_ref().map(Embedded::names).transpose()?;
    let (table, moved) = clean_names(streams.get(names)?, &kept.unwrap_or_default(), folders)?;
    let written = embedded.map(|list| list.write(&moved)).transpose()?;
    if let (Some(number), Some(written)) = (list, written) {
        *streams.get_mut(number)? = written;
    }
    *streams.get_mut(names)? = table;
    move_types(streams.get_mut(IDS)?, &moved)?;

    let mut debug = DebugInfo::read(streams.get(DEBUG)?)?;
    let mut others = Moved::new();
    if !debug.names.is_empty() {
        (debug.names, others) = clean_names(&debug.names, &BTreeSet::new(), folders)?;
    }
    let (mut modules, mut places) = (Vec::with_capacity(debug.modules.len()), Vec::new());
    for (_, module) in debug.modules()? {
        let (entry, symbols) = module
            .clean(&mut streams, &moved, &others, folders)
            .map_err(|error| format!("{}: {error}", String::from_utf8_lossy(module.name)))?;
        modules.extend(entry);
        places.push(symbols);
    }
    debug.modules = modules;
    let globals = short(&debug.head, DebugInfo::GLOBALS)?;
    if globals != NO_STREAM {
        move_references(streams.get_mut(usize::from(globals))?, &places)?;
    }
    if let Some(frames) = short(&debug.streams, DebugInfo::FRAMES)
        .ok()
        .filter(|&number| number != NO_STREAM)
    {
        move_frames(streams.get_mut(usize::from(frames))?, &moved)?;
    }
    debug.files = clean_files(&debug.files, folders)?;
    *streams.get_mut(DEBUG)? = debug.write()?;

    // The time of the build, which nothing compares since there is the GUID. The linker of LLVM writes a part of the GUID there too.
    let info = streams.get_mut(INFO)?;
    let part_of_guid = part(info, 12, 4)?.to_vec();
    put(info, 4, &part_of_guid)?;
    // The directory of the state before the last one.
    *streams.get_mut(OLD_DIRECTORY)? = Vec::new();
    number_streams(&mut streams)?;
    streams.write()
}

/// What each stream is.
fn stream_names(streams: &Streams) -> Read<BTreeMap<usize, String>> {
    let mut names = BTreeMap::from(
        [
            (INFO, "the head"),
            (TYPES, "the types"),
            (DEBUG, "the list of the modules"),
            (IDS, "the names of functions and files"),
        ]
        .map(|(number, name)| (number, name.to_owned())),
    );
    let info = streams.get(INFO)?;
    for (name, place) in named_streams(info)? {
        names.insert(long(info, place)?, name);
    }
    for (_, module) in DebugInfo::read(streams.get(DEBUG)?)?.modules()? {
        if let Some(number) = module.stream()? {
            let name = String::from_utf8_lossy(module.name);
            names.insert(number, format!("the module {name}"));
        }
    }
    Ok(names)
}

/// The streams that differ between two PDBs, each with the first place, or `None` when one of the two cannot be read.
#[must_use]
pub fn different_streams(first: &[u8], second: &[u8]) -> Option<Vec<String>> {
    let (first, second) = (Streams::read(first).ok()?, Streams::read(second).ok()?);
    let names = stream_names(&first).ok()?;
    let count = first.all.len().max(second.all.len());
    let mut lines = Vec::new();
    for number in 0..count {
        let [a, b] = [&first, &second].map(|file| file.get(number).unwrap_or_default());
        if a != b {
            let at = a.iter().zip(b).take_while(|(a, b)| a == b).count();
            let name = names.get(&number).map_or("unknown", String::as_str);
            lines.push(format!(
                "stream {number} ({name}) from its offset {at:#x} on, {} and {} bytes",
                a.len(),
                b.len()
            ));
        }
    }
    Some(lines)
}

#[cfg(test)]
mod tests {
    use super::*;

    const NATVIS: &str = "c:\\users\\me\\.rustup\\toolchains\\1\\intrinsic.natvis";
    const FUNCTION: u16 = 0x1110;
    const END: u16 = 0x0006;
    const EXPORTS: usize = 5;
    const NAMES: usize = 9;

    fn words(numbers: &[usize]) -> Vec<u8> {
        numbers.iter().flat_map(|&n| four(n).unwrap()).collect()
    }

    /// Texts with zeros behind them, and where each begins.
    fn texts(all: &[&str]) -> (Vec<u8>, Vec<usize>) {
        let (mut bytes, mut places) = (Vec::new(), Vec::new());
        for text in all {
            places.push(bytes.len());
            bytes.extend(text.bytes());
            bytes.push(0);
        }
        (bytes, places)
    }

    fn table(names: &[&str]) -> (Vec<u8>, Vec<usize>) {
        let all: Vec<&str> = [""].into_iter().chain(names.iter().copied()).collect();
        let (bytes, places) = texts(&all);
        let mut found = vec![None; 2 * names.len()];
        for (name, &place) in names.iter().zip(&places[1..]) {
            *free_place(&mut found, hash(name.as_bytes())).unwrap() = Some(place);
        }
        let mut table = words(&[0xeffe_effe, 1, bytes.len()]);
        table.extend(bytes);
        table.extend(words(&[found.len()]));
        table.extend(found.iter().flat_map(|place| words(&[place.unwrap_or(0)])));
        table.extend(words(&[names.len()]));
        (table, places[1..].to_vec())
    }

    fn symbol(kind: u16, body: &[u8]) -> Vec<u8> {
        let mut bytes = [&[0, 0], kind.to_le_bytes().as_slice(), body].concat();
        align(&mut bytes);
        let length = u16::try_from(bytes.len() - 2).unwrap();
        put(&mut bytes, 0, &length.to_le_bytes()).unwrap();
        bytes
    }

    /// What two builds of the same sources do not have in common.
    struct Build {
        root: &'static str,
        random: &'static str,
        time: usize,
        /// The number of each stream from the fifth on.
        order: [usize; 6],
    }

    const FIRST: Build = Build {
        root: "D:\\a\\native",
        random: "rustcAb12Cd",
        time: 1_700_000_000,
        order: [0, 1, 2, 3, 4, 5],
    };
    const SECOND: Build = Build {
        root: "D:\\a\\in-a-longer-path\\native",
        random: "rustcZZZZZZ",
        time: 1_800_000_000,
        order: [3, 5, 1, 0, 4, 2],
    };

    impl Build {
        /// A PDB with a module that has a function and paths, the module of the linker, and one of everything that points to a name.
        fn write(&self) -> Vec<u8> {
            let path = |rest: &str| format!("{}\\target\\{}\\{rest}", self.root, self.random);
            let number = |stream: usize| 5 + self.order[stream - 5];
            let (definition, exports) = (path("lib.def"), path("lib.dll.exp"));
            let output = format!("{}\\target\\lib.pdb", self.root);
            let (names, at) = table(&["a.rs", &definition, NATVIS, "$eip = 1"]);

            // The head, whose table names two streams.
            let (named, named_at) = texts(&["/names", "/src/headerblock"]);
            let mut info = words(&[20_000_404, self.time, 1, 11, 12, 13, 14, named.len()]);
            info.extend(&named);
            info.extend(words(&[2, 4, 1, 0b101, 0]));
            info.extend(words(&[named_at[0], number(NAMES), named_at[1], number(8)]));

            let mut types = words(&[20_040_203, 56, 4096, 4096, 0]);
            types.extend([0xff; 4]);
            types.resize(56, 0);
            let record = symbol(
                LF_UDT_MOD_SRC_LINE,
                &[words(&[4096, at[1], 7]), vec![1, 0]].concat(),
            );
            let mut ids = types.clone();
            put(&mut ids, 16, &four(record.len()).unwrap()).unwrap();
            ids.extend(record);

            // The function comes after the path, so that its place depends on it.
            let mut symbols = words(&[4]);
            let mut name = words(&[0]);
            name.extend(exports.bytes());
            name.push(0);
            symbols.extend(symbol(S_OBJNAME, &name));
            let function = symbols.len();
            let body = symbol(FUNCTION, &[0; 36]);
            symbols.extend(&body);
            let end = symbols.len();
            put(&mut symbols, function + 8, &four(end).unwrap()).unwrap();
            symbols.extend(symbol(END, &[]));
            let mut lines = words(&[FILE_CHECKSUMS, 16, at[0], 0, at[1], 0]);
            lines.extend(words(&[CROSS_SCOPE_IMPORTS, 12, at[0], 1, 77]));
            let module = [symbols.clone(), lines.clone(), words(&[0])].concat();

            let command = format!("/OUT:{output} \"/DEF:{definition}\"");
            let (values, _) = texts(&["cwd", self.root, "pdb", &output, "cmd", &command, ""]);
            let mut linker = words(&[4]);
            linker.extend(symbol(S_ENVBLOCK, &[vec![0], values].concat()));

            let reference = [words(&[0, function]), vec![1, 0]].concat();
            let globals = symbol(0x1125, &reference);
            let frames = words(&[0, 0, 0, 0, 0, at[3], 0, 0]);
            let mut list = words(&[19_980_827, 0, self.time, 0, 1]);
            list.resize(64, 0);
            list.extend(words(&[1, 2, 1, 0b10, 0]));
            list.extend(words(&[
                at[2], 40, 19_980_827, 0, 9, at[2], at[2], at[2], 0, 0, 0,
            ]));

            let entry = |stream: usize, sizes: [usize; 2], pdb: usize, names: [&str; 2]| {
                let mut entry = vec![0; 34];
                entry.extend(u16::try_from(number(stream)).unwrap().to_le_bytes());
                entry.extend(words(&[sizes[0], 0, sizes[1], 0, 0, 0, pdb]));
                entry.extend(texts(&names).0);
                align(&mut entry);
                entry
            };
            let (others, others_at) = table(&[&output]);
            let modules = [
                entry(
                    EXPORTS,
                    [symbols.len(), lines.len()],
                    0,
                    [&exports, &definition],
                ),
                entry(6, [linker.len(), 0], others_at[0], ["* Linker *", ""]),
            ]
            .concat();
            let (sources, sources_at) = texts(&["a.rs", &definition]);
            // Two modules, the second without files; then the numbers of the files, and where their names are.
            let mut files = words(&[
                0x0003_0002,
                0,
                3,
                sources_at[0],
                sources_at[1],
                sources_at[1],
            ]);
            files.extend(sources);
            align(&mut files);

            let mut head = [[0xff; 4].to_vec(), vec![0; 60]].concat();
            for (place, stream) in [(12, NO_STREAM), (16, NO_STREAM), (20, 7)] {
                let stream = if stream == NO_STREAM {
                    NO_STREAM
                } else {
                    u16::try_from(number(usize::from(stream))).unwrap()
                };
                put(&mut head, place, &stream.to_le_bytes()).unwrap();
            }
            for (place, size) in [
                (24, modules.len()),
                (28, 4),
                (36, files.len()),
                (48, 20),
                (52, others.len()),
            ] {
                put(&mut head, place, &four(size).unwrap()).unwrap();
            }
            let mut streams = vec![0xff; 18];
            streams.extend(u16::try_from(number(10)).unwrap().to_le_bytes());
            let debug = [head, modules, words(&[42]), files, others, streams].concat();

            let mut all = vec![
                Some(vec![7; 40]),
                Some(info),
                Some(types),
                Some(debug),
                Some(ids),
            ];
            let free = [module, linker, globals, list, names, frames];
            let mut placed = vec![None; free.len()];
            for (stream, place) in free.into_iter().zip(self.order) {
                placed[place] = Some(stream);
            }
            all.extend(placed);
            // One that nothing refers to, and one that does not exist.
            all.extend([Some(vec![1, 2, 3]), None]);
            Streams { page: 512, all }.write().unwrap()
        }

        fn clean(&self) -> Vec<u8> {
            clean(
                &self.write(),
                &[(PathBuf::from(self.root), "/powersharp/native")],
            )
            .unwrap()
        }
    }

    #[test]
    fn two_builds_in_different_folders_become_the_same_file() {
        assert_ne!(FIRST.write(), SECOND.write());
        assert_eq!(FIRST.clean(), SECOND.clean());

        // Nothing is left to do.
        let cleaned = FIRST.clean();
        assert_eq!(clean(&cleaned, &[]).unwrap(), cleaned);
        assert_eq!(different_streams(&cleaned, &cleaned).unwrap(), [""; 0]);
    }

    #[test]
    fn no_path_and_no_time_of_the_build_is_left() {
        let cleaned = SECOND.clean();
        let has = |bytes: &[u8]| cleaned.windows(bytes.len()).any(|part| part == bytes);

        for old in ["longer", "ZZZZZZ", "D:"] {
            assert!(!has(old.as_bytes()), "{old}");
        }
        assert!(!has(&four(SECOND.time).unwrap()));
        assert!(has(b"/OUT:/powersharp/native\\target\\lib.pdb \"/DEF:/powersharp/native\\target\\rustc\\lib.def\"\0"));
        assert!(has(b"/powersharp/native\\target\\rustc\\lib.dll.exp\0"));
    }

    #[test]
    fn what_pointed_to_a_name_or_a_symbol_still_does() {
        const DEFINITION: &[u8] = b"/powersharp/native\\target\\rustc\\lib.def";
        for build in [FIRST, SECOND] {
            let streams = Streams::read(&build.clean()).unwrap();
            let info = streams.get(INFO).unwrap();
            let find = |name| named_stream(info, name).unwrap().unwrap();
            let names = streams.get(find("/names")).unwrap();
            let name = |at: usize| text(names, 12 + at).unwrap();

            // Every name is found by its hash.
            let size = long(names, 8).unwrap();
            let count = long(names, 12 + size).unwrap();
            let place = |index: usize| long(names, 16 + size + 4 * (index % count)).unwrap();
            for index in (0..count).filter(|&index| place(index) != 0) {
                let start = hash(name(place(index))) as usize % count;
                assert!(
                    (start..start + count)
                        .take_while(|&at| place(at) != 0)
                        .any(|at| at % count == index)
                );
            }

            let ids = streams.get(IDS).unwrap();
            assert_eq!(name(long(ids, 56 + 8).unwrap()), DEFINITION);
            let list = streams.get(find("/src/headerblock")).unwrap();
            assert_eq!(long(list, 4).unwrap(), list.len());
            assert_eq!(long(list, 8).unwrap(), 0);
            let (places, _) = entries(list, 64, 40).unwrap();
            let [entry] = places[..] else {
                panic!("{places:?}")
            };
            for at in Embedded::NAMES {
                assert_eq!(name(long(list, entry + at).unwrap()), NATVIS.as_bytes());
            }

            let debug = DebugInfo::read(streams.get(DEBUG).unwrap()).unwrap();
            let modules = debug.modules().unwrap();
            let [(_, exports), (_, linker)] = &modules[..] else {
                panic!()
            };
            assert_eq!(exports.library, DEFINITION);
            let other = text(&debug.names, 12 + long(linker.head, 60).unwrap()).unwrap();
            assert_eq!(other, b"/powersharp/native\\target\\lib.pdb");
            let frames = usize::from(short(&debug.streams, 18).unwrap());
            assert_eq!(
                name(long(streams.get(frames).unwrap(), 20).unwrap()),
                b"$eip = 1"
            );
            let source = long(&debug.files, 20).unwrap();
            assert_eq!(text(&debug.files, 24 + source).unwrap(), DEFINITION);

            let module = streams.get(exports.stream().unwrap().unwrap()).unwrap();
            let lines = long(exports.head, 36).unwrap();
            assert_eq!(name(long(module, lines + 8).unwrap()), b"a.rs");
            assert_eq!(name(long(module, lines + 16).unwrap()), DEFINITION);
            assert_eq!(name(long(module, lines + 32).unwrap()), b"a.rs");
            let globals = usize::from(short(&debug.head, 20).unwrap());
            let function = long(streams.get(globals).unwrap(), 8).unwrap();
            assert_eq!(short(module, function + 2).unwrap(), FUNCTION);
            let end = long(module, function + 8).unwrap();
            assert_eq!(short(module, end + 2).unwrap(), END);
        }
    }

    /// The keys 4 and 8 want the same place of a table with two, and a linker may have met either of them first.
    #[test]
    fn the_order_of_the_embedded_files_does_not_depend_on_the_linker() {
        let list = |keys: [usize; 2]| {
            let mut list = vec![0; Embedded::HEAD];
            list.extend(words(&[2, 2, 1, 0b11, 0]));
            for key in keys {
                list.extend(words(&[key, 40, 0, 0, 0, key, key, key, 0, 0, 0]));
            }
            list
        };
        let moved = Moved::from([(4, 4), (8, 8)]);
        let [first, second] = [[4, 8], [8, 4]].map(|keys| {
            Embedded::read(&list(keys))
                .and_then(|embedded| embedded.write(&moved))
                .unwrap()
        });

        assert_eq!(first, second);
        let (places, _) = entries(&first, Embedded::HEAD, Embedded::VALUE).unwrap();
        assert_eq!(places.len(), 2);
    }

    #[test]
    fn a_report_names_the_streams_that_differ() {
        let changed = Build {
            root: "D:\\b\\native",
            ..FIRST
        };

        let lines = different_streams(&FIRST.write(), &changed.write()).unwrap();

        assert!(
            lines
                .iter()
                .any(|line| line.contains("(/names) from its offset 0x")),
            "{lines:?}"
        );
        assert!(
            lines
                .iter()
                .any(|line| line.contains("(the module * Linker *)")),
            "{lines:?}"
        );
        assert!(
            !lines.iter().any(|line| line.contains("the types")),
            "{lines:?}"
        );
        assert_eq!(different_streams(b"a", b"b"), None);
    }

    #[test]
    fn a_damaged_file_is_refused_and_never_stops_the_tool() {
        let whole = FIRST.write();
        assert!(clean(b"MZ", &[]).unwrap_err().contains("no PDB"));
        for length in 0..whole.len() {
            let _ = clean(&whole[..length], &[]);
        }
        for at in 0..whole.len() {
            let mut damaged = whole.clone();
            damaged[at] ^= 0xff;
            let _ = clean(&damaged, &[]);
            let _ = different_streams(&whole, &damaged);
        }
    }

    #[test]
    fn a_folder_is_found_in_any_spelling_and_only_as_a_whole() {
        let folders = [
            (PathBuf::from("D:\\a\\native"), "/n"),
            (PathBuf::from("C:\\cargo"), "/c"),
        ];
        let clean = |text: &str| String::from_utf8(cleaned(text.as_bytes(), &folders)).unwrap();

        assert_eq!(
            clean("d:/A/Native\\x \"D:\\a\\native\" D:\\a\\native"),
            "/n\\x \"/n\" /n"
        );
        assert_eq!(clean("D:\\a\\native-old\\x"), "D:\\a\\native-old\\x");
        assert_eq!(clean("C:\\cargo\\D:\\a\\native2"), "/c\\D:\\a\\native2");
        assert_eq!(clean("o\\rustcAbC123\\lib.def"), "o\\rustc\\lib.def");
        for same in [
            "/rustc/4fe83d/library",
            "o\\rustcAbC12\\x",
            "o\\rustcAbC123",
            "rustcAbC123\\x",
        ] {
            assert_eq!(clean(same), same);
        }
    }

    /// The toolchain has the PDB of its standard library, which the linker of Microsoft wrote for a library of rustc, for every target of
    /// Windows that is installed. It was built below `C:\a\rust\rust` or the same folder on another drive.
    ///
    /// rustc does not start in the simulator of iOS or on Android, where the tests of every crate run too.
    #[cfg(any(windows, target_os = "linux", target_os = "macos"))]
    #[test]
    fn a_real_file_is_the_same_from_every_folder() {
        const FOLDERS: [&str; 2] = ["D:\\n", "D:\\a\\much\\longer\\folder\\native"];
        let sysroot = std::process::Command::new("rustc")
            .args(["--print", "sysroot"])
            .output()
            .unwrap();
        let sysroot = PathBuf::from(String::from_utf8(sysroot.stdout).unwrap().trim());
        for target in ["x86_64", "i686", "aarch64"].map(|name| format!("{name}-pc-windows-msvc")) {
            let folder = sysroot.join("lib/rustlib").join(&target).join("lib");
            let files = std::fs::read_dir(folder).into_iter().flatten().flatten();
            for path in files
                .map(|file| file.path())
                .filter(|path| path.extension().is_some_and(|name| name == "pdb"))
            {
                let data = std::fs::read(&path).unwrap();
                let built = |folder| {
                    clean(
                        &data,
                        &["C:\\a\\rust\\rust", "D:\\a\\rust\\rust"]
                            .map(|from| (PathBuf::from(from), folder)),
                    )
                    .unwrap()
                };
                let files = FOLDERS.map(built);
                assert_ne!(files[0], files[1], "{}", path.display());

                let cleaned = [0, 1].map(|build| {
                    clean(
                        &files[build],
                        &[(PathBuf::from(FOLDERS[build]), "/powersharp/native")],
                    )
                    .unwrap()
                });

                assert!(
                    cleaned[0] == cleaned[1],
                    "{}: {:?}",
                    path.display(),
                    different_streams(&cleaned[0], &cleaned[1])
                );
                println!("{target}: {} bytes", cleaned[0].len());
            }
        }
    }
}
