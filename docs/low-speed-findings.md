# Low-speed control and RPM observations

These findings apply to the single Surface Laptop Studio 2 configuration pinned by this project: SurfaceSerialHubDriver 9.165.4.0 and SAM firmware 13.101.139.0, revision D00658B. They do not establish support for other devices or firmware versions.

**There is currently no verified way for this app to hold 500 or 1,000 RPM.** The available requests, the returned values, and physical fan behavior must be distinguished. A zero RPM response does not by itself prove that the fan stopped. This is why the v0.12.2 development UI uses **0 RPM 응답** instead of classifying zero as successful stopping or operation within a ceiling.

## Measurements on December 11, 2026

| Observation | Result | What it establishes |
| --- | --- | --- |
| Earlier bounded comparison with both fans requesting a 4,400 RPM minimum | Fan 2 responses changed from about 4,355 to 0 to 4,343 RPM after acoustic override 3 and release; fan 1 responses stayed near 4,361 RPM | A reversible change in firmware responses. It is not independent physical confirmation of fan 2 stopping. |
| Fan-2-only minimum requests after a stop request and release | 1,500 and 1,000 RPM requests were each observed for 35 seconds; the 500 RPM phase was interrupted after about 14.6 seconds | Neither completed phase established sustained rotation near its request. The 500 RPM phase was incomplete. |
| Responses during that low-speed trial | All 186 samples returned zero for both fans, including the initial stop-request phase | Zero responses persisted; they cannot establish low-speed operation or physical stopping. |
| Audible behavior during the trial | Noise was reported during the requests and ceased after request release | A relevant temporal association. It does not diagnose a stalled rotor, a sensor fault, or the exact noise source. |
| Read-only PID query after recovery | Both fans: proportional gain 2, integral gain 0.5, derivative gain 0.2; minimum output 20%, maximum output 100% | The current controller output bounds. These percentages are not RPM targets. |
| Read-only configuration query | Both fans: configured minimum 3,000 RPM, maximum 11,000 RPM | Firmware configuration values, not proof that the motor cannot rotate outside that interval. |
| Read-only queries while the machine was reported quiet | Both RPM responses were raw `00 00`; cached PWM values were 49% and 24%, unchanged across six samples | Nonzero cached PWM is not sufficient evidence that an output is enabled or a motor is rotating. |

The low-speed trial sent fan 2 requests only. It did not change fan 1 requests, global fan policy, firmware, PWM limits, or Windows power settings. Cancellation stopped the trial writer; its separate recovery process cleared fan 2's requests. The later 4,400 RPM reference phase was not reached. The subsequent diagnostic made only read requests and did not terminate the application or change its settings.

An earlier experiment on December 10 returned approximately 1,901–1,906 RPM for fan 1 and 1,981–1,989 RPM for fan 2 for roughly seven seconds after a global transition and a 1,500 RPM minimum request. The experiment then explicitly requested 3,000 RPM. A single earlier 508/550 RPM pair occurred during startup and was followed about a second later by readings above 1,500 RPM. Neither observation validates continuous 500 or 1,000 RPM control.

## What the read commands report

The following distinctions come from read-only analysis of the exact pinned firmware image. Addresses identify the relevant code in that image; they are not commands or memory-write instructions.

| FAN command | Decoded value | Limitation |
| --- | --- | --- |
| `0x01` | Cached, smoothed tachometer RPM at fan object offset `+0x74`; getter at `0x100c5df8` | The query does not take a fresh tachometer measurement. A stopped-state path sets the cache to zero without a new measurement. |
| `0x11` | Cached requested PWM duty, reached through `0x100c5cea` | Disabling the output does not necessarily clear this cache. It is not motor-current, output-enable, or physical-motion feedback. |
| `0x02` | Fourteen bytes containing three PID gains and the minimum/maximum output percentages, assembled at `0x100c65b4` | It contains no running-state, fault, or raw-tachometer status. |
| `0x10` | Global fan policy | It does not report whether either individual motor is rotating. |

The RPM update path reads a tachometer period, derives RPM, and smooths it using 75% of the previous value plus 25% of the new value. This explains why returned RPM can lag movement even when sampling is active. A separate stopped-state branch clears the raw and smoothed values.

## Shared sampling dependency

Both fans' enable and disable helpers use the same timer object, timer 0 (`0x100c5c88` and `0x100c5cb6`). The target-zero path can stop that timer even when the individual fan already has stopped state. Changing the target of another fan that is already running does not necessarily restart the timer (`0x100c63a6` through `0x100c6456`).

That timer initiates captures; capture completion selects which fan's cached RPM gets updated. Consequently, the decoded code contains a path where one fan's stop handling prevents the other fan's RPM cache from being refreshed while its drive state remains enabled.

**The live trial did not expose enough internal state to prove that it followed this path.** This is a possible explanation for zero or stale responses, not a confirmed diagnosis of the noise. The current read commands do not independently establish physical stopping.

## Implications for control

- Known application requests do not expose a way to lower the observed 20% controller output bound. A minimum-RPM request is not an exact-speed command and does not override that bound.
- The app's positive acoustic-ceiling model covers 3,300–7,500 RPM. Its mathematical minimum is above 3,200 RPM on both fans, so that model cannot express a 500 or 1,000 RPM ceiling.
- This does not prove that the physical motor could never rotate at 500 or 1,000 RPM. It means the project has not verified a supported control path that produces and maintains those speeds.
- A zero response must not be counted as successful stopping or successful ceiling control. Nonzero responses also remain observations rather than a guarantee of freshness or precise regulation.
- Further control claims require reliable observations under the relevant combination of fan modes. Repeating the same low minimum request cannot resolve the feedback ambiguity.

## Additional control-path audit, December 11, 2026

This audit looked for alternatives to repeating the unsuccessful low minimum-RPM request. It used public implementations, installed driver metadata, and offline firmware analysis. It did not send fan commands or change fan settings.

| Candidate | Evidence | Result for this device |
| --- | --- | --- |
| Another Windows Surface controller | [Rivarise/surface-control](https://github.com/Rivarise/surface-control/blob/main/docs/research.md) documents SLS2 development-device testing, but its public fan control is a minimum-RPM request. It explicitly distinguishes that request from a target or ceiling. | No independently verified 500/1,000 RPM path to adopt. |
| Linux fixed-speed UI | [hammedrz/surface-fan-control](https://github.com/hammedrz/surface-fan-control) uses the minimum request and reports testing on Surface Pro 8. | A fixed slider value does not establish a fixed physical speed; SLS2 is not its tested model. |
| Legacy Surface EC controller | [Allgamerhs/SurfaceFanControl](https://github.com/Allgamerhs/SurfaceFanControl) supports control on the 2013 Surface Pro's ITE controller, with other models limited to monitoring. | The older model's control backend is not an SLS2 backend. |
| Other SMF acoustic and ramp commands | Installed SurfaceSmfClient 8.163.8.0 contains sones-command names. The [public Windows-client analysis](https://github.com/larsschellhas/linux-surface-power/blob/main/docs/research/11-fan-charging.md) maps these cross-device commands, but the SLS2 policy uses minimum RPM, SPL ceiling, profile, and global state outputs. | In the exact installed SAM image, the FAN dispatcher has **no handlers for `0x14–0x16` or `0x19–0x1D`**. These names are not evidence of SLS2 support. |
| Standard Windows WMI fan setter | No `Win32_Fan` instances were found on this machine; Microsoft documents [`Win32_Fan.SetSpeed`](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-fan#methods) as not implemented. | No alternative RPM setter through that class. |
| Standard ACPI fine-grained fan control | The [public SLS2 ACPI dump](https://github.com/linux-surface/acpidumps/tree/master/surface_laptop_studio_2) has a `SAM FAN` object in `ssdt6.dsl`. A search of its DSDT and SSDTs found no `_FSL`, `_FIF`, `_FPS`, or `_FST` fan methods. | That public dump does not expose the standard fine-grained fan path. This is evidence about that dump, not proof about every firmware version or private interface. |
| A newer SAM firmware | The [official SLS2 update history](https://support.microsoft.com/en-us/surface/updates/surface-laptop-studio-2-update-history) lists SAM 13.101.139.0 in June 2026 and no later SAM version as checked on December 11. | The machine already has that SAM version; no newer listed SAM update supplies a demonstrated low-speed fix. |

For the offline dispatcher check, the extracted image was verified against the installed firmware capsule. At `0x100c6636` the dispatcher reads the command ID. Its ordinary cases are `0x01–0x09` and `0x0B–0x13`; at `0x100c6696` it moves on to the separate high-ID comparisons. The absent sones/ramp IDs take the default return at `0x100c66aa`. No unsupported commands were sent to test this.

The current machine's ACPI tables were also checked using the read-only Windows firmware-table APIs and existing `HKLM\HARDWARE\ACPI` cache. The API enumerated 12 SSDTs; the cache supplied 12 unique SSDTs plus one DSDT, all with valid lengths and checksums. None contained the AML names `_FSL`, `_FIF`, `_FPS`, or `_FST`. `FAN0` was present in `SsdtSurf`. This closes the standard fan-method candidate for the captured tables, while leaving private interfaces and any later dynamically loaded tables outside the claim. No AML methods were evaluated, and the raw tables remain local and excluded from the repository.

These checks narrow the available software paths. They do **not** establish that 3,000 RPM is a physical minimum, that future firmware could never support lower speeds, or that 500/1,000 RPM is now implemented. A useful next control experiment requires a distinct supported control mechanism and a way to distinguish fresh tachometer measurements from cached responses; resending the same low minimum request does not provide either.

Only summarized findings are included here. Proprietary driver/firmware images, personal runtime logs, and device identifiers are not distributed with this report.
