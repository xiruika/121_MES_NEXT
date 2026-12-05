param(
    [Parameter(Mandatory = $true)]
    [string] $AssemblyPath,

    [Parameter(Mandatory = $true)]
    [string[]] $Members
)

$ErrorActionPreference = 'Stop'

$resolvedAssemblyPath = (Resolve-Path -LiteralPath $AssemblyPath).Path
$assembly = [System.Reflection.Assembly]::LoadFrom($resolvedAssemblyPath)

$opCodes = @{}
foreach ($field in [System.Reflection.Emit.OpCodes].GetFields(
    [System.Reflection.BindingFlags]'Public,Static'))
{
    $opCode = [System.Reflection.Emit.OpCode]$field.GetValue($null)
    $opCodes[[int]$opCode.Value -band 0xFFFF] = $opCode
}

function Resolve-Operand {
    param(
        [System.Reflection.Module] $Module,
        [int] $Token,
        [Type[]] $TypeArguments,
        [Type[]] $MethodArguments
    )

    try {
        return $Module.ResolveMember(
            $Token,
            $TypeArguments,
            $MethodArguments).ToString()
    }
    catch {
        return ('0x{0:X8}' -f $Token)
    }
}

foreach ($memberSelector in $Members) {
    $parts = $memberSelector.Split('::', 2)
    if ($parts.Count -ne 2) {
        throw "Member selector must use Type::Method: $memberSelector"
    }

    $type = $assembly.GetType($parts[0], $true)
    $methodName = $parts[1]
    $methods = @(
        $type.GetMethods(
            [System.Reflection.BindingFlags]'Public,NonPublic,Instance,Static,DeclaredOnly'
        ) | Where-Object Name -eq $methodName
    )

    if ($methods.Count -eq 0) {
        throw "Method not found: $memberSelector"
    }

    foreach ($method in $methods) {
        "=== $memberSelector :: $($method.ToString()) ==="

        $body = $method.GetMethodBody()
        if ($null -eq $body) {
            '(no method body)'
            continue
        }

        $il = $body.GetILAsByteArray()
        $position = 0
        $typeArguments = if ($type.IsGenericType) {
            $type.GetGenericArguments()
        }
        else {
            [Type[]]::EmptyTypes
        }
        $methodArguments = if ($method.IsGenericMethod) {
            $method.GetGenericArguments()
        }
        else {
            [Type[]]::EmptyTypes
        }

        while ($position -lt $il.Length) {
            $instructionOffset = $position
            $first = [int]$il[$position]
            $position++

            if ($first -eq 0xFE) {
                $code = ($first -shl 8) -bor [int]$il[$position]
                $position++
            }
            else {
                $code = $first
            }

            $opCode = $opCodes[$code]
            if ($null -eq $opCode) {
                throw ('Unknown IL opcode 0x{0:X4} at IL_{1:X4}' -f $code, $instructionOffset)
            }

            $operandText = ''
            switch ($opCode.OperandType.ToString()) {
                'InlineNone' {
                }
                'ShortInlineI' {
                    $value = [int]$il[$position]
                    $operandText = if ($value -ge 0x80) {
                        $value - 0x100
                    }
                    else {
                        $value
                    }
                    $position += 1
                }
                'InlineI' {
                    $operandText = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                }
                'InlineI8' {
                    $operandText = [BitConverter]::ToInt64($il, $position)
                    $position += 8
                }
                'ShortInlineR' {
                    $operandText = [BitConverter]::ToSingle($il, $position)
                    $position += 4
                }
                'InlineR' {
                    $operandText = [BitConverter]::ToDouble($il, $position)
                    $position += 8
                }
                'ShortInlineVar' {
                    $operandText = [int]$il[$position]
                    $position += 1
                }
                'InlineVar' {
                    $operandText = [BitConverter]::ToUInt16($il, $position)
                    $position += 2
                }
                'ShortInlineBrTarget' {
                    $delta = [int]$il[$position]
                    if ($delta -ge 0x80) {
                        $delta -= 0x100
                    }
                    $position += 1
                    $operandText = 'IL_{0:X4}' -f ($position + $delta)
                }
                'InlineBrTarget' {
                    $delta = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    $operandText = 'IL_{0:X4}' -f ($position + $delta)
                }
                'InlineSwitch' {
                    $count = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    $targets = [System.Collections.Generic.List[string]]::new()
                    for ($index = 0; $index -lt $count; $index++) {
                        $delta = [BitConverter]::ToInt32($il, $position)
                        $position += 4
                        $targets.Add(('IL_{0:X4}' -f ($position + $delta)))
                    }
                    $operandText = $targets -join ', '
                }
                'InlineString' {
                    $token = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    try {
                        $operandText = '"' + $method.Module.ResolveString($token) + '"'
                    }
                    catch {
                        $operandText = '0x{0:X8}' -f $token
                    }
                }
                'InlineMethod' {
                    $token = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    $operandText = Resolve-Operand $method.Module $token $typeArguments $methodArguments
                }
                'InlineField' {
                    $token = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    $operandText = Resolve-Operand $method.Module $token $typeArguments $methodArguments
                }
                'InlineType' {
                    $token = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    $operandText = Resolve-Operand $method.Module $token $typeArguments $methodArguments
                }
                'InlineTok' {
                    $token = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    $operandText = Resolve-Operand $method.Module $token $typeArguments $methodArguments
                }
                'InlineSig' {
                    $token = [BitConverter]::ToInt32($il, $position)
                    $position += 4
                    $operandText = 'signature 0x{0:X8}' -f $token
                }
                default {
                    throw "Unsupported operand type: $($opCode.OperandType)"
                }
            }

            'IL_{0:X4}: {1,-12} {2}' -f $instructionOffset, $opCode.Name, $operandText
        }
    }
}
