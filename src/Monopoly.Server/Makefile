SPEC := ../../specs/asyncapi.yaml
GEN_DIR := Generated

.PHONY: generate clean

generate:
	@mkdir -p $(GEN_DIR)
	@echo "Codegen placeholder: regenerate C# server models from $(SPEC) into $(GEN_DIR)/"
	@echo "Example: npx @asyncapi/cli generate models csharp $(SPEC) -o $(GEN_DIR)"

clean:
	rm -rf $(GEN_DIR)
