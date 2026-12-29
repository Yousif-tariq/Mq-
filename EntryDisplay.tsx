hwfp 'use client';

import { motion } from 'framer-motion';

/**
 * Custom futuristic geometric "MAWQFI" wordmark
 */
function MawqfiWordmark({ className }: { className?: string }) {
  return (
    <svg
      viewBox="0 0 420 62"
      fill="none"
      xmlns="http://www.w3.org/2000/svg"
      className={className}
      aria-label="MAWQFI"
    >
      <path d="M10 54V16C10 10.5 16.5 8 20.5 12L38 30L55.5 12C59.5 8 66 10.5 66 16V54" stroke="currentColor" strokeWidth="7.5" strokeLinecap="round" strokeLinejoin="round" />
      <path d="M84 54V24C84 14 91 9 102 9H122C133 9 140 14 140 24V54M84 35H140" stroke="currentColor" strokeWidth="7.5" strokeLinecap="round" strokeLinejoin="round" />
      <path d="M158 10V40C158 49 164 54 174 54H180C186 54 190 50 190 44V26M190 44C190 50 194 54 200 54H206C216 54 222 49 222 40V10" stroke="currentColor" strokeWidth="7.5" strokeLinecap="round" strokeLinejoin="round" />
      <path d="M256 9H280C291 9 298 16 298 27V36C298 47 291 54 280 54H256C245 54 238 47 238 36V27C238 16 245 9 256 9ZM293 48L303 55" stroke="currentColor" strokeWidth="7.5" strokeLinecap="round" strokeLinejoin="round" />
      <path d="M320 54V23C320 14 326 9 336 9H374M320 33H364" stroke="currentColor" strokeWidth="7.5" strokeLinecap="round" strokeLinejoin="round" />
      <path d="M396 10V54" stroke="currentColor" strokeWidth="7.5" strokeLinecap="round" />
    </svg>
  );
}

/**
 * Minimalist Entry Gate Display — MAWQFI Brand Lockup on #28535A
 * Self-contained copy saved in Frist-mawqfi/
 */
export function EntryDisplay() {
  return (
    <div className="relative flex h-dvh w-screen items-center justify-center overflow-hidden bg-[#28535A] px-6 select-none">
      <motion.div
        dir="ltr"
        initial={{ opacity: 0, scale: 0.96 }}
        animate={{ opacity: 1, scale: 1 }}
        transition={{ duration: 0.5, ease: [0.16, 1, 0.3, 1] }}
        className="flex items-center justify-center gap-[clamp(1.1rem,3.5vmin,2.6rem)]"
      >
        <img
          src="/mawqfi-logo.svg"
          alt="MAWQFI Logo"
          className="h-[clamp(5.5rem,22vmin,13rem)] w-auto shrink-0 object-contain drop-shadow-[0_10px_28px_rgba(0,0,0,0.22)]"
        />

        <div className="flex flex-col items-stretch justify-center gap-[clamp(0.85rem,2.6vmin,1.75rem)]">
          <span
            dir="rtl"
            className="text-center text-[clamp(2.8rem,11vmin,6.4rem)] font-extrabold leading-[1.15] tracking-normal text-white"
          >
            موقفي
          </span>

          <MawqfiWordmark className="h-[clamp(1.35rem,4.5vmin,2.75rem)] w-full text-white" />
        </div>
      </motion.div>
    </div>
  );
}

export default EntryDisplay;
