#!/bin/bash
#
# Sign Windows files using the ESRP client (Authenticode).
# Usage: esrpsign.sh <file1> [file2 ...]
#        esrpsign.sh --file-list <manifest>
#
# Required environment variables:
#   ESRP_TOOL             - Path to ESRPClient.exe
#   ESRP_AUTH             - Path to the ESRP auth JSON file
#   SYSTEM_ACCESSTOKEN    - ADO system access token (OAuth bearer)
#
# Optional environment variables:
#   ESRP_KEYCODE          - Signing key code (default: CP-231522)
#
# The script generates the policy and input JSON files and sets the
# following ESRP client environment variables automatically:
#   ESRP_AUTH_CONFIG      - Path to the auth JSON file
#   ESRP_POLICY_CONFIG    - Path to the policy JSON file
#   ESRP_SESSION_CONFIG   - Not set; ESRP client defaults are used
#
set -euo pipefail

if [ $# -lt 1 ]; then
	echo "usage: esrpsign.sh <file> [...] | --file-list <manifest>" >&2
	exit 1
fi

file_list=""
if [ "$1" = --file-list ]; then
	if [ $# -ne 2 ]; then
		echo "error: --file-list requires one manifest path" >&2
		exit 1
	fi
	file_list="$2"
fi

if [ -z "${ESRP_TOOL:-}" ]; then
	echo "error: ESRP_TOOL environment variable must be set" >&2
	exit 1
fi
if [ -z "${ESRP_AUTH:-}" ]; then
	echo "error: ESRP_AUTH environment variable must be set" >&2
	exit 1
fi
if [ -z "${SYSTEM_ACCESSTOKEN:-}" ]; then
	echo "error: SYSTEM_ACCESSTOKEN environment variable must be set" >&2
	exit 1
fi

# Check for an overridden key code, otherwise use Microsoft Third-Party/OSS.
ESRP_KEYCODE="${ESRP_KEYCODE:-CP-231522}"
case "$ESRP_KEYCODE" in
''|*[!A-Za-z0-9._-]*)
	echo "error: invalid ESRP keycode: $ESRP_KEYCODE" >&2
	exit 1
	;;
esac

# Create the work dir and resolve its Windows path.
WORK_DIR="$(mktemp -d)"
trap 'rm -f "$WORK_DIR"/files.txt "$WORK_DIR"/input.json \
	"$WORK_DIR"/output.json "$WORK_DIR"/policy.json; rmdir "$WORK_DIR"' EXIT
WORK_DIR_WIN="$(cygpath -aw "$WORK_DIR")"

if [ -z "$file_list" ]; then
	file_list="$WORK_DIR/files.txt"
	printf '%s\n' "$@" >"$file_list"
fi

echo "==> ESRP signing tool: $ESRP_TOOL"
echo "==> Working directory: $WORK_DIR"

esrp_tool="$(cygpath -au "$ESRP_TOOL")"
if [ ! -f "$esrp_tool" ]; then
	echo "error: ESRPClient.exe not found at $ESRP_TOOL" >&2
	exit 1
fi

# Build the SignRequestFiles JSON array
echo "==> Preparing files for signing..."
files_json=""
file_count=0
while IFS= read -r file || [ -n "$file" ]; do
	file="${file%$'\r'}"
	file="$(cygpath -au "$file")"
	if [ ! -f "$file" ]; then
		echo "error: file not found: $file" >&2
		exit 1
	fi

	abs_path="$(cd "$(dirname "$file")" && pwd)/$(basename "$file")"
	win_path="$(cygpath -aw "$abs_path")"
	# Escape backslashes for JSON
	win_path_escaped="${win_path//\\/\\\\}"
	echo "    - $win_path"

	if [ -n "$files_json" ]; then
		files_json+=","
	fi
	files_json+="
	{
		\"SourceLocation\": \"$win_path_escaped\",
		\"DestinationLocation\": \"$win_path_escaped\"
	}"
	file_count=$((file_count + 1))
done <"$file_list"

if [ "$file_count" -eq 0 ]; then
	echo "error: no files to sign" >&2
	exit 1
fi
echo "==> Submitting $file_count file(s)"

# Generate the input JSON
input_json="$WORK_DIR/input.json"
output_json="$WORK_DIR/output.json"

echo "==> Generating input JSON: $input_json"
cat > "$input_json" <<-EOF
	{
		"Version": "1.0.0",
		"SignBatches": [
			{
				"SourceLocationType": "UNC",
				"DestinationLocationType": "UNC",
				"SignRequestFiles": [$files_json
				],
				"SigningInfo": {
					"Operations": [
						{
							"KeyCode": "$ESRP_KEYCODE",
							"OperationCode": "SigntoolSign",
							"ToolName": "sign",
							"ToolVersion": "1.0",
							"Parameters": {
								"OpusName": "Microsoft",
								"OpusInfo": "https://www.microsoft.com",
								"FileDigest": "/fd SHA256",
								"PageHash": "/NPH",
								"TimeStamp": "/tr \"http://rfc3161.gtm.corp.microsoft.com/TSS/HttpTspServer\" /td sha256"
							}
						},
						{
							"KeyCode": "$ESRP_KEYCODE",
							"OperationCode": "SigntoolVerify",
							"ToolName": "sign",
							"ToolVersion": "1.0",
							"Parameters": {}
						}
					]
				}
			}
		]
	}
EOF

# Generate policy JSON
echo "==> Generating policy JSON..."
policy_json="$WORK_DIR/policy.json"
cat > "$policy_json" <<-EOF
	{
		"Version": "1.0.0",
		"Intent": "ProductRelease",
		"ContentType": "Binaries",
		"ContentOrigin": "1stParty",
		"ProductState": "Current",
		"Audience": "ExternalBroad"
	}
EOF

# Use auth JSON from ESRP_AUTH
ESRP_AUTH_CONFIG="$(cygpath -aw "$ESRP_AUTH")"
export ESRP_AUTH_CONFIG
export ESRP_POLICY_CONFIG="$WORK_DIR_WIN\\policy.json"

# The ADO system access token is referenced in the auth JSON via the environment
# variable - export this so the ESRP client can pick it up when it runs.
export SYSTEM_ACCESSTOKEN

# Print generated JSON files for debugging
echo "==> Auth JSON:"
cat "$(cygpath -au "$ESRP_AUTH")"
echo ""
echo "==> Policy JSON:"
cat "$policy_json"
echo ""
echo "==> Input JSON:"
cat "$input_json"
echo ""

# Sign the files
input_json_win="$WORK_DIR_WIN\\input.json"
output_json_win="$WORK_DIR_WIN\\output.json"

echo "==> ESRP_AUTH_CONFIG=$ESRP_AUTH_CONFIG"
echo "==> ESRP_POLICY_CONFIG=$ESRP_POLICY_CONFIG"
echo "==> Running: $esrp_tool sign -i $input_json_win -o $output_json_win"
"$esrp_tool" sign \
	-i "$input_json_win" \
	-o "$output_json_win"

echo "==> Signing complete."
echo "==> Output JSON:"
cat "$output_json"
