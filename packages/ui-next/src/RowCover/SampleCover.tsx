/** A generated sleeve for stories, so none of them needs a file on disk. */
export function SampleCover({ hue = 220 }: { readonly hue?: number }) {
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 8 8"><defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="hsl(${hue} 60% 55%)"/><stop offset="1" stop-color="hsl(${hue + 50} 55% 30%)"/></linearGradient></defs><rect width="8" height="8" fill="url(#g)"/></svg>`
  return <img alt="" src={`data:image/svg+xml,${encodeURIComponent(svg)}`} />
}
