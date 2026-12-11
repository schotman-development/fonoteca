import type { SVGAttributes } from 'react'

import { ICONS, type IconName } from './icons.ts'

export type IconSize = 12 | 14 | 16 | 18 | 20 | 28

export type IconProps = Omit<SVGAttributes<SVGSVGElement>, 'children'> & {
  readonly name: IconName
  readonly size?: IconSize
  /** Names the icon for assistive technology; without it the icon is decorative. */
  readonly label?: string
}

const STROKE_WIDTH = 1.7

export function Icon({ name, size = 16, label, ...rest }: IconProps) {
  return (
    <svg
      viewBox="0 0 24 24"
      width={size}
      height={size}
      fill="none"
      stroke="currentColor"
      strokeWidth={STROKE_WIDTH}
      strokeLinecap="round"
      strokeLinejoin="round"
      role={label ? 'img' : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
      focusable="false"
      {...rest}
    >
      {ICONS[name].map((part) => (
        <path
          key={part.d}
          d={part.d}
          fill={'filled' in part ? 'currentColor' : 'none'}
          stroke={'fillOnly' in part ? 'none' : undefined}
        />
      ))}
    </svg>
  )
}
