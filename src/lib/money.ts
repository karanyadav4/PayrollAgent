// Money helpers. All amounts inside the app are integers in paise.

export type Paise = number;

export function rupeesToPaise(rupees: number | string): Paise {
  const n = typeof rupees === "string" ? Number(rupees.replace(/,/g, "")) : rupees;
  if (!Number.isFinite(n)) throw new Error(`Not a number: ${rupees}`);
  return Math.round(n * 100);
}

export function paiseToRupees(paise: Paise): number {
  return paise / 100;
}

/** Rounds paise to the nearest whole rupee (half away from zero). */
export function roundToRupee(paise: Paise): Paise {
  return Math.sign(paise) * Math.round(Math.abs(paise) / 100) * 100;
}

/** Rounds paise up to the next whole rupee. */
export function ceilToRupee(paise: Paise): Paise {
  return Math.ceil(paise / 100) * 100;
}

const inr = new Intl.NumberFormat("en-IN", {
  style: "currency",
  currency: "INR",
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

export function formatINR(paise: Paise): string {
  return inr.format(paise / 100);
}
