import type { ButtonHTMLAttributes, Ref } from 'react'

import { Icon, type IconName } from '../Icon/index.ts'
import styles from './Button.module.css'

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'tinted' | 'danger' | 'danger-ghost'
export type ButtonSize = 'sm' | 'md'

export type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  readonly variant?: ButtonVariant
  readonly size?: ButtonSize
  readonly fullWidth?: boolean
  /** Leading icon. With no children the button is square and `aria-label` names it. */
  readonly icon?: IconName
  readonly trailingIcon?: IconName
  /** React 19 passes refs as an ordinary prop; `forwardRef` is no longer needed. */
  readonly ref?: Ref<HTMLButtonElement>
}

export function Button({
  variant = 'secondary',
  size = 'md',
  fullWidth = false,
  icon,
  trailingIcon,
  className,
  type = 'button',
  children,
  ...rest
}: ButtonProps) {
  const iconSize = size === 'sm' ? 16 : 20
  const trailingIconSize = size === 'sm' ? 14 : 16
  return (
    <button
      // HTML defaults `type` to "submit", which silently submits any enclosing
      // form. In an app whose forms trigger destructive file operations, that
      // default is a hazard; opt in to submit explicitly.
      type={type}
      className={className ? `${styles.root} ${className}` : styles.root}
      data-variant={variant}
      data-size={size}
      data-full-width={fullWidth || undefined}
      data-icon-only={(icon && children == null) || undefined}
      {...rest}
    >
      {icon ? <Icon name={icon} size={iconSize} /> : null}
      {children}
      {trailingIcon ? <Icon name={trailingIcon} size={trailingIconSize} /> : null}
    </button>
  )
}
