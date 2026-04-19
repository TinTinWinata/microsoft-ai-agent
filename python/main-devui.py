from __future__ import annotations

import os
from datetime import datetime, timezone
from pathlib import Path
from typing import Annotated
from zoneinfo import ZoneInfo

from dotenv import load_dotenv
from pydantic import Field

from agent_framework import Agent
from agent_framework.openai import OpenAIChatCompletionClient
from agent_framework.devui import serve

load_dotenv(Path(__file__).resolve().parent / ".env")

_vllm_base = os.environ.get("VLLM_BASE_URL", "").strip()
if not _vllm_base:
    raise RuntimeError(
        "Set environment variable VLLM_BASE_URL to your OpenAI-compatible API base URL "
        "(for example http://localhost:8000/v1)."
    )

SERVICE_NAME = "MicrosoftAgentPocPython"
VLLM_BASE_URL = _vllm_base
VLLM_MODEL = "Qwen/Qwen3-14B-AWQ"


def get_current_time(
    location: Annotated[str, Field(description="Timezone or location to get current time for.")],
) -> str:
    """Get the current time for a given timezone or location."""
    try:
        tz = ZoneInfo(location)
        return f"The current time in {location} is {datetime.now(tz):%Y-%m-%d %H:%M:%S}."
    except Exception:
        return f"The current time is {datetime.now(timezone.utc):%Y-%m-%d %H:%M:%S} UTC."


def count_words(
    text: Annotated[str, Field(description="Plain text to count words in.")],
) -> str:
    """Count how many words are in a string (whitespace-separated)."""
    words = [w for w in text.split() if w]
    n = len(words)
    return f"The text contains {n} word{'s' if n != 1 else ''}."


def celsius_to_fahrenheit(
    celsius: Annotated[float, Field(description="Temperature in degrees Celsius.")],
) -> str:
    """Convert Celsius to Fahrenheit."""
    fahrenheit = celsius * 9.0 / 5.0 + 32.0
    return f"{celsius:g} °C is {fahrenheit:.1f} °F."


def main() -> None:
    chat_client = OpenAIChatCompletionClient(
        model=VLLM_MODEL,
        api_key="EMPTY",
        base_url=VLLM_BASE_URL,
    )

    agent = Agent(
        client=chat_client,
        instructions="You are a friendly assistant. Keep your answers brief.",
        name="MicrosoftAgentPoc",
        tools=[get_current_time, count_words, celsius_to_fahrenheit],
    )

    serve(entities=[agent], auto_open=True, instrumentation_enabled=True)


if __name__ == "__main__":
    main()
