set -eu

usage() {
    echo "usage: $0 --tunnel-name <name> [--temp-directory <directory>]" >&2
}

tunnel_name=
temp_directory=${TMPDIR:-/tmp}

while [ "$#" -gt 0 ]; do
    case "$1" in
        -n|--tunnel-name)
            [ "$#" -ge 2 ] && [ -n "$2" ] || {
                echo "error: --tunnel-name requires a value." >&2
                usage
                exit 2
            }
            tunnel_name=$2
            shift 2
            ;;
        --temp-directory)
            [ "$#" -ge 2 ] && [ -n "$2" ] || {
                echo "error: --temp-directory requires a value." >&2
                usage
                exit 2
            }
            temp_directory=$2
            shift 2
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            echo "error: unknown argument: $1" >&2
            usage
            exit 2
            ;;
    esac
done

if [ -z "$tunnel_name" ]; then
    echo "error: --tunnel-name is required." >&2
    usage
    exit 2
fi

umask 077
cli_directory="$temp_directory/vscode-tunnel"
mkdir -p "$cli_directory"

uname_m=$(uname -m)
case "$uname_m" in
    arm64|aarch64) arch="arm64" ;;
    armv7l|armv8l) arch="armhf" ;;
    x86_64) arch="x64" ;;
    *) echo "error: unsupported architecture: $uname_m" >&2; exit 1 ;;
esac

uname_s=$(uname -s)
case "$uname_s" in
    Linux)
        if [ "$arch" = "armhf" ]; then
            os="cli-linux-armhf"
        else
            os="cli-alpine-$arch"
        fi
        ;;
    Darwin)
        if [ "$arch" = "armhf" ]; then
            echo "error: unsupported architecture on macOS: $uname_m" >&2; exit 1
        fi
        os="cli-darwin-$arch"
        ;;
    MINGW*)
        if [ "$arch" = "armhf" ]; then
            echo "error: unsupported architecture on Windows: $uname_m" >&2; exit 1
        fi
        os="cli-win32-$arch"
        ;;
    *) echo "error: unsupported OS: $uname_s" >&2; exit 1 ;;
esac

code_url="https://code.visualstudio.com/sha/download?build=stable&os=$os"

curl -fL --retry 3 $code_url -o "$cli_directory/vscode-cli.tar.gz"

tar -xzf "$cli_directory/vscode-cli.tar.gz" -C "$cli_directory"

code="$cli_directory/code"
cli_data="$cli_directory/data"

"$code" --cli-data-dir "$cli_data" tunnel user login --provider github

"$code" --cli-data-dir "$cli_data" tunnel --accept-server-license-terms --name "$tunnel_name"
