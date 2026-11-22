# 0022 — Sonic similarity, heard locally

**Status:** accepted, 2026-11-22

## Context

The owner asked for "songs that sound like this" and artists that sound alike,
with no provider to ask: nothing the catalogue holds says what a song sounds
like. Essentia's `discogs-effnet-bs64-1` model (an EfficientNet trained on
Discogs' genre and style labels, 18 MB, run by `essentia-tensorflow`) turns
16 kHz mono audio into one 1280-number vector per patch of about three seconds;
the mean over a song's patches is the song's vector, and two songs are alike
as their vectors' cosine is near 1.

Measured on this VM, which has no AVX: `essentia-tensorflow` imports and runs;
`TensorflowPredictEffnetDiscogs(output="PartitionedCall:1")` gives
`(patches, 1280)`; a whole song of four to six minutes takes about 2.5 s on one
core (2.25 s mean over the 18 songs below). Neighbours of 12 songs looked right
by ear — blues with blues, orchestral with orchestral.

**Window against whole song**, 18 songs from the test library (blues, rock,
Wagner and Shostakovich, jazz, game score, Bocelli, Vivaldi), the window taken
from the middle, compared with the whole-song vector:

| window | cosine to whole, mean | cosine, worst | nearest neighbour same as whole's | top-3 overlap | time, 18 songs |
| --- | --- | --- | --- | --- | --- |
| 30 s | 0.959 | 0.885 | 0.67 | 0.81 | 12.8 s |
| 60 s | 0.981 | 0.956 | 0.61 | 0.83 | 12.6 s |
| 90 s | 0.989 | 0.975 | 0.72 | 0.89 | 19.7 s |
| whole | 1 | 1 | 1 | 1 | 40.5 s |

The neighbour agreement is noisy: 18 songs, several from one album, so the
nearest song is often one of two near-equals. The cosine is the steadier figure.

## Decision

**A second embedding question in the Analyse pass**, as tempo and key were
(ADR 0017): an `IEmbeddingMeasurer` run through the Essentia venv's interpreter
(`Fonoteca:EssentiaPythonPath`), reading the model from its own setting
(`Fonoteca:EffnetModelPath`). Either empty means not asked: nothing is
decoded, nothing stamped. The model is not shipped and not downloaded by the
application; putting the file there is the installer's step.

**The window is 60 seconds from the middle of the song** (the whole song when
shorter). Its vector is within 0.96 cosine of the whole song's on every song
measured and costs a third of the time, 0.7 s against 2.25 s. 30 s loses too
much (worst 0.885); 90 s gains 0.01 for 50 percent more time.

**Answers, never rankings.** The vector (`MediaFile.Embedding`, `real[]`) is
kept as the model made it, with the model's tag (`EmbeddingModel`, so a later
model's vectors are never compared with these) and the "we asked" stamp
(`EmbeddingMeasuredUtc`, rule 1: a song the model could not read is stamped
too). The neighbours and the artist centroid are rules over the stored vectors
(`SonicSimilarity`, pure, in Domain): cosine, nearest first, songs without a
vector left out, ties in the order given, a count limit; the artist's vector is
the unit-length mean of its songs'. Changing the rule needs no second decode.

A scan that sees the audio change clears the vector, the model tag and the
stamp, as it does the measurement and the tempo. The vector is a column apart,
read by no list projection, as `Waveform` is.

## Consequences

- The first pass after turning it on costs about 0.7 s a file on one core, plus
  the decode of the window: about 20 hours of one core for 100,000 files, a
  third of that at six cores.
- 5 KB a row of `real[]`, 500 MB for 100,000 files, read only by the
  similarity query. Nearest neighbours are a scan of every vector; fine to the
  tens of thousands, a vector index (pgvector) is the answer beyond, and
  would be a dependency to ask about.
- Weaker where the model was not trained: classical music and film or choral
  scores sit close together as "orchestral" whatever the composer, period or
  forces, because Discogs' labels do not tell them apart. Expect good
  neighbours for popular genres and loose ones for classical.
- Licence: Essentia is AGPL, as for tempo and key; the Discogs-EffNet model is
  published by the Music Technology Group under CC BY-NC-SA 4.0, which the
  owner accepted for a personal, self-hosted library.

## Serving it: ranked per request, read in parts

Subsonic's `getSonicSimilarTracks` and `findSonicPath` (OpenSubsonic
`sonicSimilarity`, version 1), `getSimilarSongs`, `getSimilarSongs2` (an
artist's centroid, the artist's own songs left out) and `similarArtist` in
`getArtistInfo`/`getArtistInfo2` (the artists whose centroid is nearest) all
rank the stored vectors when asked. Nothing is cached: the stored vector is
the answer and the ranking is a rule. A song with no vector, or an artist
none of whose songs has one, answers an empty list; an id that names nothing
held is error 70.

Measured with 100,000 synthetic 1280-number vectors in PostgreSQL 18 (10,000
artists, 10 songs each), six cores, the API's own query path:

| way | time |
| --- | --- |
| EF streaming, one connection, Cosine in doubles | 7.0 s |
| raw reader, one connection (decode alone) | 5.5 s; ranking alone 2.0 s in doubles, about 0.3 s in lanes |
| raw reader, 2 / 4 / 6 parts at once (decode alone) | 3.9 s / 2.8 s / 2.8 s |
| **chosen: 4 parts, lane dot products** | **nearest 50: 2.7 to 3.0 s; a 25-song path: 3.4 s; every artist's centroid: 3.4 s** |

Decoding a `real[]` is the cost, not the scan, so the library is read in four
parts by the last byte of an id (a UUIDv7 leaves it random), each into a
collector of its own (`SonicScans`) that keeps the best `count` songs, the
best song per path step, or an artist's running sum; the parts are merged. A
request holds only that, never the half gigabyte. About 3 s is slow for a
button and fine for an instant mix started from a song; past a few hundred
thousand files the answer is the vector index above, and nothing in the
Subsonic layer would change.

**`findSonicPath` is not a walk over neighbours.** A walk that asked "nearest
to here, but nearer the end" at each step would scan the library once per
step. A path is one scan: its steps are the points at even distances along
the line between the two songs' vectors, each snapped to the song nearest it
(a song nearest two steps keeps the first, so a path can be shorter than the
`count` asked for). It holds at most 25 songs, the extension's default,
because each step is a dot product per song held. Both ends are in the path
as the extension requires, and each `similarity` is the song's cosine to the
first. Songs that are copies of either end's recording are left out of the
steps, and a song's own copies out of its neighbours.

An artist's songs are the files on albums billed to them, as their page lists.
Only vectors of the target's model are compared; an artist's model is the one
that made most of their vectors.
