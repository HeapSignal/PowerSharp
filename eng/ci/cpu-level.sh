#!/usr/bin/env bash
# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Which vector instructions the processor of a runner has (T25.14.08, T26.11.06). The runners of GitHub are of several kinds and a job gets any of them, so a comparison at 512 bits runs on some
# days and not on others: this says in the log and in the summary of the job which of them it was. The tests themselves decide what they can run.
#
#   cpu-level.sh    writes one line, and avx512=true or avx512=false to GITHUB_OUTPUT: F, BW and VL, which the kernels for AVX-512 need
set -euo pipefail

case "$(uname -s)" in
  Linux)
    name="$(sed -n 's/^model name[[:space:]]*: //p' /proc/cpuinfo | head -n 1)"
    flags=" $(sed -n 's/^\(flags\|Features\)[[:space:]]*: //p' /proc/cpuinfo | head -n 1) "
    ;;
  Darwin)
    name="$(sysctl -n machdep.cpu.brand_string)"
    if [ "$(uname -m)" = arm64 ]; then
      flags=" neon "
    else
      flags=" $(sysctl -n machdep.cpu.features machdep.cpu.leaf7_features | tr '\n' ' ' | tr '[:upper:]' '[:lower:]' | sed 's/sse4\.1/sse4_1/') "
    fi
    ;;
  *)
    # Windows, where only the runtime tells it. PowerShell 7 is on every runner.
    name="$(pwsh -NoProfile -Command '(Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()' | tr -d '\r')"
    # shellcheck disable=SC2016
    flags=" $(pwsh -NoProfile -Command '
      $x86 = "System.Runtime.Intrinsics.X86."
      $sets = [ordered]@{ sse4_1 = "Sse41"; avx2 = "Avx2"; avx512f = "Avx512F"; avx512bw = "Avx512BW"; avx512vl = "Avx512F+VL" }
      $found = foreach ($set in $sets.Keys) { if (([type]($x86 + $sets[$set]))::IsSupported) { $set } }
      if ([System.Runtime.Intrinsics.Arm.AdvSimd]::IsSupported) { $found = @($found) + "neon" }
      $found -join " "' | tr -d '\r') "
    ;;
esac

levels=()
for level in sse4_1 avx2 avx512f avx512bw avx512vl neon asimd; do
  if [[ "$flags" == *" $level "* ]]; then levels+=("$level"); fi
done
avx512=false
if [[ "$flags" == *" avx512f "* && "$flags" == *" avx512bw "* && "$flags" == *" avx512vl "* ]]; then avx512=true; fi

line="Processor: ${name:-$(uname -m)}. Vector instructions: ${levels[*]:-none}. AVX-512 with F, BW and VL: $avx512."
echo "$line"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then printf '%s\n\n' "$line" >> "$GITHUB_STEP_SUMMARY"; fi
if [ -n "${GITHUB_OUTPUT:-}" ]; then echo "avx512=$avx512" >> "$GITHUB_OUTPUT"; fi
